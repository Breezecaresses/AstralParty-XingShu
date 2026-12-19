import assert from 'node:assert/strict';
import type { PlatformGameBinding } from '../shared/platformAccountClient.ts';
import { savedHistory } from '../shared/playerProfile.ts';
import { parseQqBotProfile } from '../shared/qqBotProfile.ts';

const grantId = 'test-grant';
const access = { version: 1, scope: 'profile.read', status: 'linked', grantId, expiresAt: Date.now() + 60_000 } as const;
const binding: PlatformGameBinding = {
  id: 'binding-42', gameUid: '45678', gameNick: '测试', platform: 'STEAM_CN', platformLabel: 'Steam',
  isPrimary: true, verified: true, verifiedSource: 'fixture', boundAt: 1, qqBotAccess: access,
};
const envelope = { bindingId: binding.id, gameUid: binding.gameUid, platform: binding.platform, grantId, scope: 'profile.read' };
const observedAt = '2024-03-05T05:10:00+08:00';
const snapshot = { playerId: 45678, name: '测试', level: 18 };
const account = { platform: 'PHONE_CN', observedAt, snapshot };
const row = { time: Date.UTC(2024, 2, 1), heroId: 102, mapId: 1, rank: 1 };
const exact = { ...row, index: 4, replayId: '0123456789012345', version: '3.3.0' };
const parse = (account: unknown) => parseQqBotProfile({ ...envelope, account }, binding, grantId);
const parseSnapshot = (fields: object) => parse({ ...account, snapshot: { ...snapshot, ...fields } });

assert.equal(parse(null), null);
assert.equal(parse(account)?.snapshot.matches, null);
assert.deepEqual(parseSnapshot({ matches: [] })?.snapshot.matches, []);
assert.equal(parseSnapshot({ playerId: binding.gameUid })?.snapshot.playerId, snapshot.playerId);
for (const platform of ['STEAM_CN', 'STEAM', 'PHONE_CN']) {
  assert.equal(parse({ ...account, platform })?.platform, platform);
}

// Inputs can be full library responses. Nothing outside the allowlist,
// including fields nested on otherwise valid records, may follow the result.
const privateField = 'private-fixture-must-not-leak';
const first = { ...exact, participants: [privateField], token: privateField, resultAt: 99, detailAvailable: true };
const second = { ...row, time: row.time / 1000 - 20, rank: 2, replayId: '0000000000000000' };
const usage = { id: 102, fightCount: 123, doneCount: 120, winCount: 60 };
const input = {
  ...envelope, refreshToken: privateField,
  account: {
    ...account, role: privateField, device: privateField, friends: [privateField], access_token: privateField,
    snapshot: {
      ...snapshot, matches: [first, second], email: privateField, skins: [42], altArts: [43], exp: 9999,
      heroes: [{ id: 102, fightCount: 123, level: 88, skin: 93, potential: [123], note: privateField }, { id: 119 }],
    },
    official: {
      inventory: [{ id: 52, count: 53 }], career: { matches: 300, wins: 201, skins: 42, data: privateField },
      heroUsage: [{ ...usage, source: privateField, owned: true }], battlePass: { note: privateField },
    },
  },
};
const parsed = parseQqBotProfile(input, binding, grantId)!;
assert.deepEqual(parsed, {
  platform: 'PHONE_CN', role: 'CLOUD', observedAt,
  snapshot: {
    ...snapshot, exp: 0, skins: [], altArts: [],
    heroes: [{ id: 102, fightCount: 123, level: 0, skin: 0, exp: 0, breakthrough: false }],
    matches: [exact, { ...second, replayId: '', index: 0, version: '' }],
  },
  official: {
    inventory: [], career: { matches: 300, wins: 201, heroes: 0, adorns: 0, skins: 0 }, heroUsage: [usage],
  },
});
assert.ok(!JSON.stringify(parsed).includes(privateField));
assert.ok(!JSON.stringify(parsed).includes(grantId));
first.rank = 4;
input.account.official.heroUsage[0].winCount = 1;
assert.equal(parsed.snapshot.matches?.[0].rank, 1);
assert.deepEqual(parsed.official?.heroUsage, [usage]);
const history = savedHistory(binding, [], parsed, binding.gameUid)!;
assert.deepEqual(history.career, { matches: 300, wins: 201 });
assert.deepEqual(history.careerHeroes, [usage]);
assert.equal(history.records[0].replayId, exact.replayId);
assert.equal(history.records[0].resultAt, Date.parse(observedAt));
assert.equal(history.records[1].time, second.time * 1000);
assert.equal(parseSnapshot({ matches: Array(1000).fill(row) })?.snapshot.matches?.length, 1000);

const mismatch = { code: 'PROFILE_ID_MISMATCH' };
const invalid = { code: 'PROFILE_INVALID_RESPONSE' };
for (const changes of [
  { bindingId: 'other' }, { gameUid: 45678 }, { gameUid: '45679' }, { platform: 'STEAM' },
  { grantId: 'other' }, { scope: 'profile.write' }, { scope: ['profile.read'] }, { scope: undefined },
]) {
  assert.throws(() => parseQqBotProfile({ ...envelope, ...changes, account: null }, binding, grantId), mismatch);
}
assert.throws(() => parseQqBotProfile(input, { ...binding, verified: false }, grantId), mismatch);
assert.throws(() => parseQqBotProfile({ ...input, grantId: '' }, binding, ''), mismatch);
assert.throws(() => parseQqBotProfile({ ...input, grantId: 'untrusted/path' }, binding, 'untrusted/path'), mismatch);
for (const qqBotAccess of [undefined, null, { ...access, grantId: 'new-grant' }, { ...access, expiresAt: 1 },
  { ...access, status: 'revoked' as const }]) {
  assert.throws(() => parseQqBotProfile(input, { ...binding, qqBotAccess }, grantId), mismatch);
}
assert.throws(() => parseQqBotProfile({ ...input, platform: 'STEAM_GLOBAL' },
  { ...binding, platform: 'STEAM_GLOBAL' }, grantId), mismatch);
const unsafe = '9007199254740993';
assert.throws(() => parseQqBotProfile({ ...envelope, gameUid: unsafe, account: {
  ...account, snapshot: { ...snapshot, playerId: unsafe },
} }, { ...binding, gameUid: unsafe }, grantId), mismatch);
for (const platform of ['STEAM_GLOBAL', 'BILIBILI', 'TAPTAP', null]) {
  assert.throws(() => parse({ ...account, platform }), mismatch);
}
for (const playerId of [45679, '45679', '045678', null, { toString: () => '45678' }]) {
  assert.throws(() => parseSnapshot({ playerId }), mismatch);
}
for (const raw of [null, [], false, Object.create(envelope), { ...envelope }]) {
  assert.throws(() => parseQqBotProfile(raw, binding, grantId), invalid);
}
for (const bad of [false, { ...account, snapshot: null }, { ...account, observedAt: '2024-02-31T12:00:00Z' },
  { ...account, observedAt: '2024-01-01' }, { ...account, observedAt: 'not-a-date' },
  { ...account, observedAt: new Date(Date.now() + 60_000).toISOString() }]) {
  assert.throws(() => parse(bad), invalid);
}
for (const fields of [{ name: {} }, { name: 'x'.repeat(101) }, { level: -1 }, { heroes: Array(257).fill(usage) },
  { heroes: [{ id: 0, fightCount: 1 }] }, { heroes: [{ id: 101, fightCount: -1 }] }]) {
  assert.throws(() => parseSnapshot(fields), invalid);
}
for (const official of [
  { career: { matches: 2, wins: 3 } }, { career: { matches: 30 } }, { heroUsage: Array(257).fill(usage) },
  { heroUsage: [{ ...usage, doneCount: 125 }] }, { heroUsage: [{ ...usage, winCount: 121 }] },
  { heroUsage: [{ ...usage, fightCount: Number.MAX_SAFE_INTEGER + 1 }] },
]) {
  assert.throws(() => parse({ ...account, official }), invalid);
}
for (const matches of [
  {}, Array(1001).fill(row), [null], [row, null], [row, { ...row, rank: 65 }], [{ ...row, time: Date.now() + 60_000 }],
  [{ ...row, heroId: 1_000_001 }], [{ ...row, version: 'v'.repeat(65) }], [{ ...row, index: -1 }],
  [{ ...row, replayId: privateField }], [{ ...row, time: 0 }], [{ ...row, heroId: 0 }],
]) {
  assert.throws(() => parseSnapshot({ matches }), { code: 'PROFILE_INVALID_MATCHES', message: 'PROFILE_INVALID_MATCHES' });
}
console.log('PASS QQ Bot profile scope, binding, projection, counters, replay and size limits');
