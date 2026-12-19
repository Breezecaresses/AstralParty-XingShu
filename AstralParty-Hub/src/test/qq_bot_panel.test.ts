import assert from 'node:assert/strict';
import { armPanelWake, cancellationFailure, limitGroup, linkCheckFeedback, nextPanelWake } from '../pages/account/qqBotPanelState.ts';
import { observeQqClock, qqLocalDeadline, qqNow, subscribeQqClock } from '../shared/qqBotClock.ts';

assert.equal(cancellationFailure(404), 'expired');
assert.equal(cancellationFailure(410), 'expired');
assert.equal(cancellationFailure(409), 'uncertain');
assert.equal(cancellationFailure(501), 'uncertain');
assert.equal(cancellationFailure(), 'cancelFailed');
assert.equal(linkCheckFeedback(true, false, true), 'retryProfile');
assert.equal(linkCheckFeedback(true, true, false), 'linked');
assert.equal(linkCheckFeedback(false, true, false), 'pending');
assert.equal(linkCheckFeedback(false, false, true), 'notLinked');

const limits = { query: 300, cancel: 0, unlink: 0 };
assert.equal(limits[limitGroup('check')], 300);
assert.equal(limits[limitGroup('start')], 300);
assert.equal(limits[limitGroup('cancel')], 0);
limits[limitGroup('cancel')] = 250;
assert.equal(limits[limitGroup('unlink')], 0);

const original = Date.now;
let now = Date.UTC(2026, 8, 18, 12);
Date.now = () => now;
const tasks = new Map<number, { callback: () => void; delay: number }>();
let timer = 0;
const clock = {
  setTimeout(callback: () => void, delay: number) {
    tasks.set(++timer, { callback, delay });
    return timer;
  },
  clearTimeout(id: number) { tasks.delete(id); },
};
function advance(expected: number, late = 0) {
  assert.equal(tasks.size, 1);
  const task = tasks.get(timer)!;
  assert.equal(task.delay, expected);
  tasks.delete(timer);
  now += expected + late;
  task.callback();
}

try {
  assert.equal(nextPanelWake(now, [now - 1, NaN], [Infinity]), Infinity);
  assert.equal(nextPanelWake(now, [now + 10_000], [now + 1800, now + 3200]), now + 200);
  assert.equal(nextPanelWake(now, [now + 50], [now + 1750]), now + 50);
  let wakes = 0;
  const wake = () => { wakes++; };
  const maxDelay = 2_147_483_647;
  const long = now + 2 * maxDelay + 10;
  armPanelWake(long, wake, clock);
  advance(maxDelay);
  advance(maxDelay);
  assert.equal(wakes, 0);
  advance(10);
  assert.equal(wakes, 1);
  assert.equal(tasks.size, 0);
  // A suspended WebView can deliver the first segment after final expiry.
  armPanelWake(now + maxDelay + 300, wake, clock);
  advance(maxDelay, 500);
  assert.equal(wakes, 2);
  assert.equal(tasks.size, 0);
  const cancel = armPanelWake(now + maxDelay + 300, wake, clock);
  advance(maxDelay);
  cancel();
  assert.equal(tasks.size, 0);

  // The platform clock affects the command and grant, never local backoff.
  const command = now + 30_000;
  const cooldown = now + 29_000;
  const before = Date.now();
  let changes = 0;
  const stop = subscribeQqClock(() => { changes++; });
  observeQqClock(new Date(now + 20_000).toUTCString(), now, now);
  assert.equal(changes, 1);
  const local = qqLocalDeadline(command);
  assert.equal(local - now, command - qqNow());
  assert.equal(nextPanelWake(now, [local, cooldown], []), local);
  assert.equal(now, before);
  observeQqClock(new Date(now + 60_000).toUTCString(), now, now);
  assert.equal(nextPanelWake(now, [qqLocalDeadline(command), cooldown], []), cooldown);
  stop();
} finally {
  Date.now = original;
}
console.log('PASS QQ panel cancellation, recheck, independent backoff, long timers and server clock');
