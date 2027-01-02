import { gameCatalog, type LibraryAccount } from './gameLibrary.ts';
import { rankCareerHeroes, type CareerHero } from './heroUsage.ts';
import { matchResult, replayTuples, resultEvidence, validReplayId } from './matchResults.ts';
import { careerTotals, personalStats, type CareerSummary, type StatsMatch } from './personalStats.ts';
import type { PlatformGameBinding } from './platformAccountClient.ts';
import type { PublicPlayerSnapshot } from './webCloudClient.ts';

export type ProfileBinding = Pick<PlatformGameBinding, 'gameUid' | 'platform' | 'verified'>;
type Binding = Pick<ProfileBinding, 'gameUid' | 'platform'>;
export interface ProfileAccount {
  platform: string;
  observedAt: string;
  snapshot: { playerId: string | number; name: string; level: number; matches: ProfileMatch[] | null;
    heroes?: { id: number; fightCount?: number }[] };
  official?: LibraryAccount['official'];
}
type Mode = { id: number; group: number };
export type ProfileMatch = StatsMatch & { resultAt?: number | null };
export type ProfileSource = 'local' | 'cloud' | 'combined' | 'public';
export interface PlayerHistory {
  source: ProfileSource;
  // Internal provenance. Never included in the public card.
  cloudUid?: string;
  observedAt?: number;
  includesPublic?: boolean;
  records: ProfileMatch[];
  career?: CareerSummary;
  careerObservedAt?: number;
  careerHeroes?: CareerHero[];
  level?: number;
  name: string;
}

export const DAY_MS = 86400000;

export const supportsCnLookup = (platform: string) =>
  ['STEAM_CN', 'STEAM', 'TAPTAP', 'BILIBILI', 'WEGAME', 'ANDROID_CN', 'IOS_CN', 'PHONE_CN', 'XIAOMI', 'VIVO', 'OPPO', 'M4399'].includes(platform);

export function profileReplayPath(id: string | undefined) {
  // Keep the opt-out on refresh and when opening this link in a new tab.
  return validReplayId(id) ? '/player/replay?mid=' + id + '&server=cn&history=off' : undefined;
}

// Encode a local civil date as an integer, so adding a day always advances one
// calendar cell, including on 23/25-hour days. Format these ordinals in UTC.
export function calendarDay(date: Date): number {
  return Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) / DAY_MS;
}

export function calendarRange(today: number, year?: number) {
  if (!year) return { start: today - 364, end: today };
  return {
    start: Date.UTC(year, 0, 1) / DAY_MS,
    end: Math.min(today, Date.UTC(year + 1, 0, 1) / DAY_MS - 1),
  };
}

function observation(value?: string, now = Date.now()) {
  const time = Date.parse(value ?? '');
  return time > 0 && time <= now ? time : undefined;
}

// A newer device inventory or a match-only response cannot date lifetime totals.
// On ties the caller supplies the higher-priority source last.
type CareerSnapshot = Pick<PlayerHistory, 'career' | 'careerObservedAt'>;
function careerSource(sources: CareerSnapshot[]) {
  let best: CareerSnapshot | undefined;
  for (const source of sources) {
    if (careerTotals(source.career) && (!best || (source.careerObservedAt ?? 0) >= (best.careerObservedAt ?? 0))) {
      best = source;
    }
  }
  return best;
}

function careerFields(source?: CareerSnapshot): CareerSnapshot {
  const career = careerTotals(source?.career);
  return { career, careerObservedAt: career ? source?.careerObservedAt : undefined };
}

export function latestCareer(...sources: CareerSnapshot[]) {
  return careerFields(careerSource(sources));
}

// Keep the timestamp of this result even when a merged history is cached.
// Sources are ordered from lower to higher priority for ties. A missing
// result can never erase a known one.
function acceptResult(target: ProfileMatch, candidate: ProfileMatch, time = candidate.time) {
  const before = resultEvidence(target, gameCatalog.modes);
  const next = resultEvidence(candidate, gameCatalog.modes);
  if (!next || next < before || (next === before && (target.resultAt ?? 0) > (candidate.resultAt ?? 0))) return;
  // The result, date, character and mode are one observation. Keeping the
  // old mode can turn a corrected win into an unknown result.
  target.time = time;
  target.heroId = candidate.heroId;
  target.mapId = candidate.mapId;
  target.rank = candidate.rank;
  if (candidate.resultAt) target.resultAt = candidate.resultAt;
  else delete target.resultAt;
  if (candidate.mutators?.length) target.mutators = candidate.mutators;
  if (candidate.mapDifficultyId && candidate.mapDifficultyId > 0) target.mapDifficultyId = candidate.mapDifficultyId;
}

function matchTime(record: ProfileMatch, now: number) {
  if (!record || !Number.isSafeInteger(record.time) || record.time <= 0
      || !Number.isSafeInteger(record.mapId) || !Number.isSafeInteger(record.heroId)) return;
  const time = record.time < 1e12 ? record.time * 1000 : record.time;
  return time <= now ? time : undefined;
}

// If an ID's timestamp or other fields were corrected, a later source may
// still use the old tuple without an ID. Keep those aliases on the in-memory
// result only, never on a serialized row or a shared profile card.
const replayAliases = new WeakMap<ProfileMatch, Set<string>>();
const tupleOf = (row: ProfileMatch, time = row.time) => [time, row.heroId, row.mapId].join(':');

// Resolve legacy rows only after seeing every replay ID. When two replays
// share the tuple, an unidentified row cannot safely correct either result.
export function normalizeHistory(records: readonly ProfileMatch[], now = Date.now()): ProfileMatch[] {
  const tuples = replayTuples(records, record => {
    const time = matchTime(record, now);
    return time ? replayAliases.get(record) ?? tupleOf(record, time) : undefined;
  });
  const unique = new Map<string, ProfileMatch>();
  for (const record of records) {
    const time = matchTime(record, now);
    if (!time) continue;
    const { heroId, mapId } = record;
    const tuple = tupleOf(record, time);
    const id = validReplayId(record.replayId) ? record.replayId : tuples.get(tuple);
    if (id === null) continue;
    const key = id ?? tuple;
    let match = unique.get(key);
    if (!match) {
      match = { time, heroId, mapId, rank: 0 };
      if (id) match.replayId = id;
      if (record.mutators?.length) match.mutators = record.mutators;
      if (record.mapDifficultyId && record.mapDifficultyId > 0) match.mapDifficultyId = record.mapDifficultyId;
      unique.set(key, match);
    } else {
      if (!match.mutators?.length && record.mutators?.length) match.mutators = record.mutators;
      if (!match.mapDifficultyId && record.mapDifficultyId && record.mapDifficultyId > 0) match.mapDifficultyId = record.mapDifficultyId;
    }
    if (id) {
      const inherited = replayAliases.get(record);
      if (inherited || match.time !== time || match.heroId !== heroId || match.mapId !== mapId) {
        const aliases = replayAliases.get(match) ?? new Set([tupleOf(match)]);
        aliases.add(tuple);
        if (inherited) for (const alias of inherited) aliases.add(alias);
        replayAliases.set(match, aliases);
      }
    }
    acceptResult(match, record, time);
  }
  return [...unique.values()].sort((a, b) => b.time - a.time);
}

export function sameProfileChannel(platform: string, source: string) {
  return platform === source || (platform === 'STEAM_CN' && source === 'STEAM')
    || (platform === 'STEAM' && source === 'STEAM_CN');
}

export function savedHistory(
  binding: ProfileBinding, accounts: ProfileAccount[], cloud?: LibraryAccount | null, cloudUid?: string,
  remoteNow = Date.now(),
): PlayerHistory | null {
  if (binding.verified !== true) return null;
  const { platform, gameUid } = binding;
  const samePlayer = (a: ProfileAccount) => String(a?.snapshot?.playerId) === gameUid
    && (a.snapshot.matches == null || Array.isArray(a.snapshot.matches));
  const locals = accounts.filter(a => samePlayer(a) && sameProfileChannel(platform, a.platform));
  // Cloud logins may be for another game account. Never substitute the active
  // account, a similarly named character, or a CN account for the global server.
  const remote = cloud && supportsCnLookup(platform) && samePlayer(cloud)
    && String(cloudUid) === gameUid
    && (cloud.platform === 'PHONE_CN' || sameProfileChannel(platform, cloud.platform))
    ? cloud : undefined;
  const now = Date.now();
  const observed = (account: ProfileAccount) => observation(account.observedAt, account === remote ? remoteNow : now);
  const sources: ProfileAccount[] = (remote ? [...locals, remote] : locals)
    .sort((a, b) => (observed(a) ?? 0) - (observed(b) ?? 0));
  const latest = sources[sources.length - 1];
  if (!latest) return null;
  const records = normalizeHistory(sources.flatMap(a => {
    const resultAt = a === remote ? observed(a) : undefined;
    const rows = a.snapshot.matches ?? [];
    // A server clock sample can validate its own rows, not local future data.
    const checked = a !== remote && remoteNow > now ? rows.filter(row => matchTime(row, now)) : rows;
    return checked.map(row => {
      const stamp = row?.resultAt;
      return { ...row, resultAt: a !== remote && stamp != null && Number.isSafeInteger(stamp)
        && stamp > 0 && stamp <= now ? stamp : resultAt };
    });
  }), remote ? Math.max(now, remoteNow) : now);
  return {
    cloudUid: remote ? gameUid : undefined, observedAt: observed(latest),
    source: locals.some(a => a.snapshot.matches?.length) && remote?.snapshot.matches?.length ? 'combined'
      : remote?.snapshot.matches?.length || !locals.length ? 'cloud' : 'local',
    records, name: typeof latest.snapshot.name === 'string' ? latest.snapshot.name : '',
    level: Number.isFinite(latest.snapshot.level) ? latest.snapshot.level : undefined,
    ...latestCareer(...sources.map(a => ({ career: a.official?.career, careerObservedAt: observed(a) }))),
    careerHeroes: rankCareerHeroes(...sources.flatMap(a => [a.official?.heroUsage, a.snapshot.heroes])),
  };
}

export function publicHistory(binding: Binding, player: PublicPlayerSnapshot): PlayerHistory {
  if (!supportsCnLookup(binding.platform) || !player || String(player.uid) !== binding.gameUid) {
    throw new Error('PROFILE_ID_MISMATCH');
  }
  if (player.matches != null && !Array.isArray(player.matches)) throw new Error('PROFILE_INVALID_MATCHES');
  const observedAt = observation(player.observedAt) ?? (!player.cached && !player.observedAt ? Date.now() : undefined);
  return {
    source: 'public', name: typeof player.nick === 'string' ? player.nick : '',
    level: Number.isFinite(player.level) ? player.level : undefined, observedAt,
    ...careerFields({ career: player.career, careerObservedAt: observedAt }),
    records: normalizeHistory((player.matches ?? []).map(row => ({ ...row, resultAt: observedAt }))),
  };
}

export function mergeProfileHistory(saved: PlayerHistory | null, recent?: PlayerHistory, now = Date.now()) {
  if (!saved || !recent) return recent ?? saved;
  const newer = recent.observedAt !== saved.observedAt
    ? (recent.observedAt ?? 0) > (saved.observedAt ?? 0)
    : (recent.records[0]?.time ?? 0) >= (saved.records[0]?.time ?? 0);
  // A response may contain the lifetime counters even when it has no individual matches.
  const selected = careerSource(newer ? [saved, recent] : [recent, saved]);
  const totals = careerFields(selected);
  if (!saved.records.length) {
    return {
      ...recent, ...totals, careerHeroes: saved.careerHeroes,
      cloudUid: selected === saved || saved.careerHeroes?.length ? saved.cloudUid : undefined,
    };
  }
  if (!recent.records.length) return { ...saved, ...totals };
  return {
    ...saved, includesPublic: true,
    name: newer && recent.name ? recent.name : saved.name,
    level: newer ? recent.level ?? saved.level : saved.level,
    ...totals,
    observedAt: newer ? recent.observedAt : saved.observedAt,
    records: normalizeHistory(newer ? [...saved.records, ...recent.records] : [...recent.records, ...saved.records], now),
  };
}

export function profilePeriod(records: readonly ProfileMatch[], modes: readonly Mode[], start: number, end: number) {
  const days = Array.from({ length: end - start + 1 }, () => ({ count: 0, wins: 0, decided: 0 }));
  const matches = records.filter(record => {
    const day = days[calendarDay(new Date(record.time)) - start];
    if (!day) return false;
    const { outcome } = matchResult(record.rank, record.mapId, modes);
    day.count++;
    if (outcome !== 'unknown') day.decided++;
    if (outcome === 'win') day.wins++;
    return true;
  });
  const stats = personalStats(matches, modes);
  const active = days.filter(d => d.count > 0).length;
  const heroes = stats.byHero.filter(g => g.id > 0);
  return { start, end, days, matches, stats, active, heroes };
}

export type ProfilePeriod = ReturnType<typeof profilePeriod>;

export interface MatchFilters { hero?: string; mode?: string; outcome?: string }

// The list, preview and copied link must use exactly the same matches, before
// pagination. Excluded games still interrupt a streak (e.g. "wins only").
export function filteredPeriod(period: ProfilePeriod, modes: readonly Mode[], day: number | undefined, filters: MatchFilters) {
  const { hero, mode, outcome } = filters;
  if (day == null && !hero && !mode && !outcome) return period;
  let best = 0, run = 0;
  const rows = period.matches.filter(m => {
    const result = matchResult(m.rank, m.mapId, modes).outcome;
    const keep = (day == null || calendarDay(new Date(m.time)) === day)
      && (!hero || String(m.heroId) === hero) && (!mode || String(m.mapId) === mode)
      && (!outcome || result === outcome);
    run = keep && result === 'win' ? run + 1 : 0;
    best = Math.max(best, run);
    return keep;
  });
  const filtered = profilePeriod(rows, modes, day ?? period.start, day ?? period.end);
  filtered.stats.longestWinStreak = best;
  return filtered;
}
