import assert from 'node:assert/strict';
import { inventorySnapshot, localLibraryReader } from '../shared/localLibraryRead.ts';
import type { LibraryAccount, PlayedMatch } from '../shared/gameLibrary.ts';

const row = { time: 23, rank: 1, heroId: 2, mapId: 3, replayId: '1234567890123456', detailAvailable: false } as PlayedMatch;
function account(platform: string, matches: PlayedMatch[] | null): LibraryAccount {
  return {
    platform, role: 'MAIN', observedAt: '2026-01-01',
    snapshot: { playerId: 42, matches, name: platform, heroes: [], skins: [], altArts: [], exp: 0, level: 1 },
  };
}

const fresh = { profile: '1:1', history: '1:1' };
const steam = { key: 'STEAM_CN:42', version: fresh };
const tap = { key: 'TAPTAP:42', version: fresh };
const primary = account('STEAM_CN', [row]);
const second = account('TAPTAP', null);
type Load = Parameters<typeof localLibraryReader>[1];
type Reply = Awaited<ReturnType<Load>>;
const queries: Parameters<Load>[0][] = [];
const waiting: ((value: Reply) => void)[] = [];
const reader = localLibraryReader(false, query => {
  queries.push(query);
  return new Promise(resolve => waiting.push(resolve));
});
async function send(reply: Reply) {
  const request = reader();
  waiting.shift()!(reply);
  return request;
}

const first = await send({ entries: [{ ...steam, account: primary }, { ...tap, account: second }] });
assert.deepEqual(queries[0], { view: 'library', inventory: false, known: {}, detailFlags: true });
assert.equal(await send({ entries: [steam, tap] }), first, 'idle refresh preserves array identity');
assert.deepEqual(queries[1].known, { [steam.key]: fresh, [tap.key]: fresh });

const moved = { ...steam, version: { ...fresh, profile: '1:2' } };
const updated = await send({ entries: [tap, { ...moved, account: account('STEAM_CN', []) }] });
assert.equal(updated[0], second);
assert.equal(updated[1].snapshot.matches, primary.snapshot.matches, 'inventory sync keeps the original history');
const loaded = { ...tap, version: { ...fresh, profile: '1:2' } };
const empty = await send({ entries: [moved, { ...loaded, account: account('TAPTAP', []) }] });
assert.deepEqual(empty[1].snapshot.matches, [], 'first successful empty history is distinct from a missing one');

const detail = { ...moved, version: { profile: '1:2', history: '1:2' } };
const newest = account('STEAM_CN', [{ ...row, detailAvailable: true }]);
const slow = reader();
const fast = reader();
waiting.pop()!({ entries: [{ ...detail, account: newest }] });
const result = await fast;
waiting.pop()!({ entries: [moved, loaded] });
await slow;
assert.deepEqual(result, [newest], 'detail-only change and removed account');
assert.equal(await send({ entries: [detail] }), result, 'late completion cannot replace newer versions');
assert.deepEqual(queries.at(-1)?.known, { [detail.key]: detail.version });
await assert.rejects(send({ entries: [tap] }), /Missing local account/);
assert.equal(await send({ entries: [detail] }), result);
await assert.rejects(send({ entries: [moved] }), /Missing local account/);
await send({ entries: [{ ...detail, account: newest }] });
assert.deepEqual(queries.at(-1)?.known, {}, 'recover an incomplete update with a full account on retry');
const legacy = [primary, second];
const inventory = await localLibraryReader(true, async () => legacy)();
assert.equal(inventory[0].snapshot.matches, null);
assert.equal(inventory[0].snapshot.heroes, primary.snapshot.heroes);
assert.equal(inventory[1], second);
assert.deepEqual(inventorySnapshot(primary), inventory[0]);
assert.deepEqual(primary.snapshot.matches, [row], 'inventory must not mutate shared snapshots');
assert.equal(await send(legacy), legacy);
const none = await send({ entries: [] });
assert.deepEqual(queries.at(-1)?.known, {});
assert.deepEqual(none, []);
assert.equal(await send({ entries: [] }), none);

// Equal timestamps and duplicate UIDs on two channels. Only the matching
// raw row can change, regardless of sorting or subsequent cloud corrections.
const rows = Array.from({ length: 1000 }, (_, i) => ({ ...row, index: i }));
const ver = { profile: '1:1', history: '1:1:0', order: '1:1' };
const baseline = { key: steam.key, version: ver, account: account('STEAM_CN', rows) };
const start = await send({ entries: [baseline, { ...tap, account: second }] });
const one = { key: steam.key, version: { ...ver, history: '1:1:1' }, detailFlags: '0'.repeat(999) + '1' };
const after = await send({ entries: [tap, one] });
assert.equal(after[0], second);
const changed = after[1].snapshot.matches!;
assert.equal(changed.filter((match, i) => match === rows[i]).length, 999);
assert.equal(changed[999].detailAvailable, true);
assert.equal(start[0].snapshot.matches![999].detailAvailable, false);
const outside = { ...one, version: { ...ver, history: '1:1:2' } };
assert.equal(await send({ entries: [tap, outside] }), after, 'change outside the top 1000');
const profile = account('STEAM_CN', []);
profile.snapshot.level++;
const both = { key: steam.key, version: { ...ver, profile: '1:2', history: '1:1:3' },
  account: profile, detailFlags: '0'.repeat(1000) };
const combined = await send({ entries: [tap, both] });
assert.equal(combined[1].snapshot.matches![999].detailAvailable, false);
assert.equal(combined[1].snapshot.level, profile.snapshot.level);
for (const bad of [{ detailFlags: '01' }, { detailFlags: 'x'.repeat(1000) },
  { version: { ...one.version, order: '1:2' } }]) {
  await send({ entries: [baseline, { ...tap, account: second }] });
  await assert.rejects(send({ entries: [tap, { ...one, ...bad }] }), /Invalid local match flags/);
  await send({ entries: [tap, baseline] });
  assert.deepEqual(queries.at(-1)?.known, { [tap.key]: fresh }, 'only the affected account needs recovery');
}

await localLibraryReader(true, async query => {
  assert.deepEqual(query, { view: 'library', inventory: true, known: {} });
  return { entries: [] };
})();
console.log('PASS local library reuse, account isolation, ordering, detail changes, retry, legacy and inventory');
