import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { libraryRefresh, librarySessions } from '../shared/libraryRefresh.ts';

const jobs: { force: boolean; finish: () => void }[] = [];
const published: number[] = [];
const queue = libraryRefresh(async (force, current) => {
  const id = jobs.length;
  await new Promise<void>(finish => jobs.push({ force, finish }));
  if (current()) published.push(id);
});
mock.timers.enable({ apis: ['setTimeout'] });
try {
  const passive = queue.request();
  assert.equal(queue.request(), passive);
  const forced = queue.request(true);
  for (let i = 0; i < 50; i++) assert.equal(queue.request(true), forced);
  mock.timers.tick(22_000);
  assert.equal(jobs.length, 1);
  jobs[0].finish();
  await passive;
  assert.deepEqual(jobs.map(j => j.force), [false, true]);
  assert.equal(queue.request(true), queue.request());
  jobs[1].finish();
  await forced;
  assert.deepEqual(published, [0, 1]);

  const old = queue.request();
  const after = queue.request(true);
  queue.reset();
  await after;
  const fresh = queue.request();
  jobs[2].finish();
  await old;
  assert.equal(queue.request(), fresh);
  assert.equal(jobs.length, 4, 'cancel the queued manual read on an account change');
  jobs[3].finish();
  await fresh;
  assert.deepEqual(published, [0, 1, 3]);

  const slow = queue.request();
  const waiting = queue.request(true);
  mock.timers.tick(25_000);
  await waiting;
  jobs[4].finish();
  await slow;
  assert.equal(jobs.length, 5, 'no late refresh after the maximum wait');
} finally {
  mock.timers.reset();
}
const one = { connectionId: 'a', platformId: 'STEAM_CN', livePlayerId: 7, connectionState: 'CONNECTED',
  boundRole: 'MAIN', runtimeVersion: '1', lastSeenAt: '2026-01-01' };
const beat = { ...one, lastSeenAt: '2026-01-03' };
const two = { ...one, connectionId: 'b', livePlayerId: 8 };
const before = [one, two];
assert.equal(librarySessions(before, [beat, two]), before);
for (const change of [{ connectionId: 'new' }, { livePlayerId: null }, { boundRole: 'ALT' },
  { platformId: 'TAPTAP' }, { connectionState: 'CLOSED' }, { runtimeVersion: '2' }]) {
  const next = [{ ...one, ...change }, two];
  assert.equal(librarySessions(before, next), next);
}
assert.notEqual(librarySessions(before, [two, one]), before);
const duplicate = { ...two, livePlayerId: 7, lastSeenAt: '2026-01-02' };
const after = [beat, duplicate];
assert.equal(librarySessions([one, duplicate], after), after, 'a different connection may now be newest');
console.log('PASS library manual refresh coalescing, deadline, account changes and session heartbeats');
