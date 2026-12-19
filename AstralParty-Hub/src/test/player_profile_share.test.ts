import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { calendarDay, normalizeHistory, profilePeriod } from '../shared/playerProfile.ts';
import { createCard, decodeCard, encodeCard, shareableCardHash, type ProfileCard } from '../shared/profileCard.ts';

const time = new Date(2025, 5, 14, 12).getTime();
const day = calendarDay(new Date(time));
const period = profilePeriod(normalizeHistory([
  { time, rank: 1, mapId: 1, heroId: 1_000_001, replayId: '0123456789012345' },
  { time: time - 1000, rank: 2, mapId: 1, heroId: 101 },
]), gameCatalog.modes, day, day);
const fields = { name: true, results: true, calendar: true, heroes: true };
const prefix = '星'.repeat(30) + '🌟';
const card = createCard(period, prefix + ' B', fields);
assert.equal(card.name, prefix, 'truncating after a space must preserve canonical names');
assert.deepEqual(card.heroes, [101]);
assert.deepEqual(card.results?.formHeroIds, [101, null], 'unknown heroes retain their trend slot');
const hash = shareableCardHash(card);
assert.ok(hash);
const decoded = decodeCard(hash);
assert.deepEqual(decoded, card);
assert.ok(!JSON.stringify(decoded).includes('0123456789012345'));

// A card can disclose either game field without implicitly sharing the other
// one, the platform name, or any of the account's private fields.
const game = { nick: '  月下\u202e星河  ', uid: '900719925474099312', bindingId: 'private', grantId: 'secret' };
const withIdentity = (gameNick: boolean, gameUid: boolean, name = false) => createCard(period, '星旅人',
  { ...fields, gameNick, gameUid, name }, false, undefined, undefined, game);
const anonymous = withIdentity(false, false);
assert.equal(anonymous.game, undefined);
assert.equal(anonymous.name, undefined);
assert.ok(shareableCardHash(anonymous)?.startsWith('#v6.'));
assert.deepEqual(createCard(period, prefix, fields, false, undefined, undefined, game), card);
for (const [showNick, showUid] of [[true, false], [false, true], [true, true]]) {
  const selected = withIdentity(showNick, showUid);
  const link = shareableCardHash(selected);
  assert.ok(link?.startsWith('#v7.'));
  assert.deepEqual(decodeCard(link!), {
    ...anonymous, game: { ...(showNick && { nick: '月下星河' }), ...(showUid && { uid: game.uid }) },
  });
  assert.equal(decodeCard(link!.replace('#v7.', '#v6.')), null);
}
assert.equal(decodeCard(hash.replace('#v6.', '#v7.')), null);
const both = withIdentity(true, true, true);
assert.equal(both.name, '星旅人');
assert.deepEqual(decodeCard(shareableCardHash(both)!), both);
assert.equal(createCard(period, '', { ...fields, gameNick: true, gameUid: true }, false,
  undefined, undefined, { nick: ' \u202e', uid: '' }).game, undefined);
const careerOnly = createCard(profilePeriod([], [], day, day), '', { ...fields, gameUid: true },
  false, { matches: 300, wins: 200 }, undefined, { uid: '00123456' });
assert.deepEqual(decodeCard(shareableCardHash(careerOnly)!)?.game, { uid: '00123456' });
for (const invalid of [null, [], {}, { uid: 12345 }, { uid: '0' }, { uid: '12345 ' }, { uid: '1'.repeat(19) },
  { nick: '' }, { nick: 4 }, { nick: '月下\u202e' }, { nick: '星'.repeat(33) }, { uid: '123', grantId: 'secret' }]) {
  assert.equal(decodeCard(encodeCard({ ...card, game: invalid } as ProfileCard)), null);
}
assert.equal(shareableCardHash({ start: day, end: day, game: { uid: '12345' } }), null);

// Neither the full career nor the ranking can cross into a filtered snapshot.
const filtered = createCard(period, '', fields, true, { matches: 300, wins: 200 }, [{ id: 102, fightCount: 250 }]);
assert.equal(filtered.career, undefined);
assert.equal(filtered.careerHeroes, undefined);
assert.deepEqual(filtered.heroes, [101]);
assert.deepEqual(decodeCard(shareableCardHash(filtered)!), filtered);

// Invalid and overlong fragments must never be offered for copying.
assert.equal(shareableCardHash({ ...card, heroes: [1_000_001] }), null);
assert.equal(shareableCardHash({ ...card, days: [30] }), null);
assert.equal(shareableCardHash({ start: day, end: day + 365, days: Array(366).fill(100_000) }), null);
assert.equal(shareableCardHash({ start: day, end: day + 365, days: Array(100_000).fill(1) }), null);
assert.equal(shareableCardHash({ start: day, end: day, name: prefix }), null);
console.log('Profile card sharing checks passed.');
