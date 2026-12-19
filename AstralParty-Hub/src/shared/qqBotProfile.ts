import type { LibraryAccount, PlayedMatch } from './gameLibrary.ts';
import type { CareerHero } from './heroUsage.ts';
import { validReplayId } from './matchResults.ts';
import { careerTotals } from './personalStats.ts';
import type { PlatformGameBinding } from './platformAccountClient.ts';
import { sameProfileChannel } from './playerProfile.ts';
import { checkMatchList } from './profileRequests.ts';
import { qqBotGrant } from './qqBotProtocol.ts';
import { qqNow } from './qqBotClock.ts';

type Failure = 'PROFILE_ID_MISMATCH' | 'PROFILE_INVALID_RESPONSE' | 'PROFILE_INVALID_MATCHES';

function fail(code: Failure = 'PROFILE_INVALID_RESPONSE'): never {
  // Do not include any part of the untrusted response in diagnostics.
  throw Object.assign(new Error(code), { code });
}

function object(value: unknown): value is Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const proto = Object.getPrototypeOf(value);
  return proto === Object.prototype || proto === null;
}

function count(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0;
}

function observedAt(value: unknown): string {
  if (typeof value !== 'string' || value.length > 40 ||
      !/^\d{4}-\d\d-\d\dT(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d(?:\.\d{1,9})?(?:Z|[+-]\d\d:\d\d)$/.test(value)) fail();
  const time = Date.parse(value);
  const day = value.slice(0, 10);
  if (!(time > 0 && time <= qqNow()) || new Date(day).toISOString().slice(0, 10) !== day) fail();
  return value;
}

function matches(value: unknown): PlayedMatch[] | null {
  if (value == null) return null;
  if (!Array.isArray(value) || value.length > 1000) fail('PROFILE_INVALID_MATCHES');
  const rows = Array.from(value, (raw: unknown): PlayedMatch => {
    if (!object(raw)) fail('PROFILE_INVALID_MATCHES');
    const { time, heroId, mapId, rank } = raw;
    const index = raw.index ?? 0;
    const replayId = raw.replayId ?? '';
    const version = raw.version ?? '';
    if (!count(time) || !count(heroId) || heroId > 1_000_000 || !count(mapId) || !count(rank) ||
        !count(index) || index > 2_147_483_647 || typeof version !== 'string' || version.length > 64 ||
        /[\u0000-\u001f\u007f]/.test(version) ||
        (replayId !== '' && replayId !== '0000000000000000' && !validReplayId(replayId))) {
      fail('PROFILE_INVALID_MATCHES');
    }
    return { time, heroId, mapId, rank, index, replayId: validReplayId(replayId) ? replayId : '', version };
  });
  // This read-only endpoint must not silently cache a partial response.
  try {
    if (!checkMatchList(rows, qqNow())) return rows;
  } catch {
    // Normalize the shared validator's exception to the same typed error.
  }
  return fail('PROFILE_INVALID_MATCHES');
}

function heroes(value: unknown, usage: boolean): CareerHero[] {
  if (value == null) return [];
  if (!Array.isArray(value) || value.length > 256) fail();
  const result: CareerHero[] = [];
  for (const raw of value) {
    if (!object(raw) || !count(raw.id) || !raw.id || raw.id > 1_000_000) fail();
    // Older role cards have no cumulative counters.
    if (!usage && raw.fightCount == null) continue;
    if (!count(raw.fightCount)) fail();
    const hero: CareerHero = { id: raw.id, fightCount: raw.fightCount };
    if (usage && raw.doneCount != null) {
      if (!count(raw.doneCount) || raw.doneCount > hero.fightCount) fail();
      hero.doneCount = raw.doneCount;
    }
    if (usage && raw.winCount != null) {
      if (!count(raw.winCount) || raw.winCount > (hero.doneCount ?? hero.fightCount)) fail();
      hero.winCount = raw.winCount;
    }
    if (hero.fightCount) result.push(hero);
  }
  return result;
}

function official(value: unknown): LibraryAccount['official'] {
  if (value == null) return;
  if (!object(value)) fail();
  const result: NonNullable<LibraryAccount['official']> = { inventory: [] };
  if (value.career != null) {
    if (!object(value.career)) fail();
    const { matches, wins } = value.career;
    if (!count(matches) || !count(wins) || wins > matches) fail();
    const totals = careerTotals({ matches, wins });
    if (totals) result.career = { ...totals, heroes: 0, adorns: 0, skins: 0 };
  }
  const usage = heroes(value.heroUsage, true);
  if (usage.length) result.heroUsage = usage;
  return result;
}

/** Project onto the profile-only fields. Never spread a Bot account or its nested objects. */
export function parseQqBotProfile(
  raw: unknown, binding: PlatformGameBinding, grantId: string,
): LibraryAccount | null {
  if (!object(raw)) fail();
  const { id, platform, gameUid } = binding;
  const grant = qqBotGrant(binding);
  if (!grant || grant.grantId !== grantId ||
      raw.bindingId !== id || raw.platform !== platform || raw.gameUid !== gameUid ||
      raw.grantId !== grantId || raw.scope !== 'profile.read') fail('PROFILE_ID_MISMATCH');
  const account = raw.account;
  if (account === null) return null;
  if (!object(account) || !object(account.snapshot)) fail();
  const snapshot = account.snapshot;
  const playerId = Number(gameUid);
  if (!Number.isSafeInteger(playerId) || (snapshot.playerId !== playerId && snapshot.playerId !== gameUid) ||
      typeof account.platform !== 'string' ||
      (account.platform !== 'PHONE_CN' && !sameProfileChannel(platform, account.platform))) fail('PROFILE_ID_MISMATCH');

  const { name, level } = snapshot;
  if (typeof name !== 'string' || name.length > 200 || Array.from(name).length > 100 ||
      /[\u0000-\u001f\u007f]/.test(name) || !count(level) || level > 10_000) fail();
  // Fill the library's required non-profile fields locally with empty values.
  return {
    platform: account.platform, role: 'CLOUD', observedAt: observedAt(account.observedAt),
    snapshot: {
      playerId, name, level, matches: matches(snapshot.matches), exp: 0, skins: [], altArts: [],
      heroes: heroes(snapshot.heroes, false).map(({ id, fightCount }) =>
        ({ id, fightCount, level: 0, exp: 0, skin: 0, breakthrough: false })),
    },
    official: official(account.official),
  };
}
