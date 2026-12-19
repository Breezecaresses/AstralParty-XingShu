import assert from 'node:assert/strict';
import { loadProfileHistory } from '../shared/profileHistoryLoader.ts';
import { profileRequests } from '../shared/profileRequests.ts';
import { openingRange, profileReturn, rememberProfileView, type ProfileView } from '../shared/profileView.ts';

const binding = { id: 'alternate', platform: 'STEAM_CN', gameUid: '45678', verified: true };
const primary = { ...binding, id: 'main', gameUid: '23456' };
const view: ProfileView = {
  year: 2025, selected: 20100, expanded: true, filters: { mode: '1', outcome: 'win' }, page: 2,
  section: 'list', range: 'all', fields: { name: false, results: true, calendar: false, heroes: true },
};
rememberProfileView('entry', 'owner', binding, view);
assert.deepEqual(profileReturn('entry', 'owner', [primary, binding]), { id: 'alternate', view });
assert.equal(profileReturn('new', 'owner', [binding]), undefined);
assert.equal(profileReturn('entry', 'other', [binding]), undefined);
for (const changed of [primary, { ...binding, verified: false }, { ...binding, platform: 'STEAM_GLOBAL' },
  { ...binding, gameUid: primary.gameUid }]) {
  assert.equal(profileReturn('entry', 'owner', [changed]), undefined);
}
profileRequests.clearPrivate();
assert.equal(profileReturn('entry', 'owner', [binding]), undefined);
assert.equal(openingRange('all', false, true), 'all');
assert.equal(openingRange('filtered', false, true), 'filtered', 'require reconfirmation after clearing the last filter');
assert.equal(openingRange('career', true, true), 'filtered');
assert.equal(openingRange(undefined, false, false), 'all');
assert.equal(openingRange(undefined, false, true), 'career');

// Reproduce a QR login immediately after a game. Old device snapshots have
// no hero appearance counters. Both versions need the same single cloud read.
const now = Date.now();
const signal = new AbortController().signal;
const row = { time: now - 1000, heroId: 102, mapId: 1, rank: 1, index: 0, version: '1', replayId: '' };
const observedAt = new Date(now).toISOString();
let reads = 0, identities = 0;
const native = {
  async page() {
    return { platform: binding.platform, playerId: binding.gameUid, matches: [row], level: 2, name: 'local', observedAt, next: null };
  },
  async identify() { identities++; profileRequests.observeOwner(binding.gameUid); },
  async cloud() {
    reads++;
    return { identity: { uid: binding.gameUid }, account: {
      platform: 'PHONE_CN', role: 'MAIN', observedAt,
      snapshot: { playerId: 45678, name: 'cloud', level: 2, exp: 0, heroes: [], skins: [], altArts: [],
        matches: [{ ...row, time: now - 900_000 }] },
      official: { inventory: [], heroUsage: [{ id: 102, fightCount: 20, doneCount: 19, winCount: 15 }] },
    } };
  },
};
globalThis.fetch = async () => { throw new Error('No public lookup expected'); };
for (const cold of [false, true]) {
  profileRequests.clearPrivate();
  reads = identities = 0;
  if (!cold) profileRequests.observeOwner(binding.gameUid);
  const reader = { ...native, async page() {
    return { ...await native.page(), heroes: cold ? undefined : [{ id: 102, fightCount: 20 }] };
  } };
  for (let i = 0; i < 3; i++) {
    const result = await loadProfileHistory(binding, 'desktop', signal, false, reader);
    assert.equal(result.partial, false);
    assert.equal(result.history?.records.length, 2);
    assert.deepEqual(result.history?.careerHeroes, [{ id: 102, fightCount: 20, winCount: 15, doneCount: 19 }]);
  }
  assert.equal(reads, 1);
  assert.equal(identities, cold ? 1 : 0);
}
profileRequests.clearPrivate();
profileRequests.observeOwner(primary.gameUid);
reads = identities = 0;
const other = await loadProfileHistory(binding, 'other', signal, false, native);
assert.equal(other.history?.records.length, 1);
assert.equal(other.history?.cloudUid, undefined);
assert.equal(reads + identities, 0);
console.log('PASS profile replay return, share scope and recent device games after login');
