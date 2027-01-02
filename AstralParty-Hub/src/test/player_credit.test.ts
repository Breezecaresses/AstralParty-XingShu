import assert from 'node:assert/strict';
import { fetchPlayerCredit } from '../shared/webCloudClient.ts';

const body = (uid: string, more: object = {}) => ({
  uid, nick: '玩家', score: 97, tier: 'excellent', tierLabel: '极佳', recordedMatches: 12, giveUpCount: 0, giveUpRate: 0, likesCount: 1,
  breakdown: { base: 90, disconnectPenalty: 0, completionBonus: 5, likesBonus: 2, communityRiskPenalty: 0, adminDelta: 0 }, ...more,
});
let calls: string[] = [];
let answer: unknown;
let status = 200;
globalThis.fetch = async (url, init) => {
  assert.equal(String(url), '/api/credit/profiles');
  assert.equal(new Headers(init?.headers).get('Authorization'), null, 'no login goes along');
  calls.push(String(init?.body));
  return Response.json(answer, { status });
};

answer = { profiles: { 11: body('11') } };
const [credit, same] = await Promise.all([fetchPlayerCredit(' 11 '), fetchPlayerCredit('11')]);
assert.equal(credit.score, 97);
assert.equal(credit.breakdown?.completionBonus, 5);
assert.equal(same, credit);
await fetchPlayerCredit('11');
assert.deepEqual(calls, ['{"uids":["11"]}'], 'one request for the same player');

await assert.rejects(fetchPlayerCredit('abc'), /UID/);
assert.equal(calls.length, 1);

// Somebody else's numbers, or none, must not be shown as this player's.
for (const [uid, wrong] of [['12', { profiles: {} }], ['13', { profiles: { 13: body('14') } }], ['14', {}], ['15', { profiles: { 15: body('15', { score: 'x' }) } }]] as const) {
  answer = wrong;
  await assert.rejects(fetchPlayerCredit(uid), /CREDIT/);
}
// An older answer without the parts is still good.
answer = { profiles: { 16: body('16', { breakdown: undefined }) } };
assert.equal((await fetchPlayerCredit('16')).breakdown, undefined);
answer = { profiles: { 17: body('17', { breakdown: { base: 90 } }) } };
assert.equal((await fetchPlayerCredit('17')).breakdown, undefined);

// What failed is asked for again.
status = 500;
await assert.rejects(fetchPlayerCredit('18'));
status = 200;
answer = { profiles: { 18: body('18') } };
assert.equal((await fetchPlayerCredit('18')).uid, '18');

calls = [];
const gone = new AbortController();
gone.abort();
await assert.rejects(fetchPlayerCredit('19', gone.signal));
assert.equal(calls.length, 0);
console.log('player credit: PASS');
