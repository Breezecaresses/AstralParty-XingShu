type Mode = { id: number; group: number };
type Match = { rank: number; mapId: number };

export const validReplayId = (id: unknown): id is string => typeof id === 'string' && /^(?!0{16}$)\d{16}$/.test(id);

// Lookup also accepts custom codes. An all-zero placeholder is never a replay.
// Sharing and matching saved records still require a canonical 16-digit ID.
export function replayLookupId(id: unknown): string {
  const clean = typeof id === 'string' ? id.trim() : '';
  return /^(?!0+$)[A-Za-z0-9_-]{4,64}$/.test(clean) ? clean : '';
}

// An anonymous summary may identify one replay, several (null) or none
// (undefined). Scan first so the choice never depends on arrival order.
export function replayTuples<T extends { replayId?: string }>(
  rows: readonly T[], tupleOf: (row: T) => string | ReadonlySet<string> | undefined,
) {
  const tuples = new Map<string, string | null>();
  const register = (key: string, id: string) => {
    const prior = tuples.get(key);
    tuples.set(key, prior === undefined || prior === id ? id : null);
  };
  for (const row of rows) {
    if (!validReplayId(row?.replayId)) continue;
    const keys = tupleOf(row);
    if (typeof keys === 'string') register(keys, row.replayId);
    else if (keys) for (const key of keys) register(key, row.replayId);
  }
  return tuples;
}

// Group 2 also contains tutorials, solo play, practice and a team mode.
// Only known individual contests use rank as a personal placement.
export function matchMode(modeId: number, modes: readonly Mode[]) {
  const group = modes.find(m => m.id === modeId)?.group;
  if (group === 1 && [4, 6, 9, 10, 12, 13].includes(modeId)) return 'pve';
  if (group === 2) {
    if ([1, 3, 7].includes(modeId)) return 'individual';
    if (modeId === 11) return 'team';
    if (modeId === 2) return 'tutorial';
    if (modeId === 5) return 'solo';
    if (modeId === 8) return 'practice';
  }
  return 'unknown';
}

const unrankedLabels = {
  team: ['组队', 'Team PvP'], tutorial: ['新手', 'Tutorial'],
  solo: ['单人', 'Solo'], practice: ['练习', 'Practice'],
};

const validRank = (rank: number) => Number.isSafeInteger(rank) && rank >= 1 && rank <= 64;

// A team, solo or practice mode is a real correction even when there is no
// personal rank to display. Unknown modes and pending results are weaker data.
export function resultEvidence(record: Match, modes: readonly Mode[]) {
  const mode = matchMode(record.mapId, modes);
  if (record.rank === 0 && mode in unrankedLabels) return 2;
  if (!validRank(record.rank)) return 0;
  return mode === 'unknown' ? 1 : 2;
}

// An individual result needs an opponent and exactly one holder of the rank.
export function uniquePlacement<T extends { rank?: number }>(rank: number, players: readonly T[]) {
  if (players.length < 2 || !validRank(rank) || rank > players.length) return undefined;
  const ranked = players.filter(p => p.rank === rank);
  return ranked.length === 1 ? ranked[0] : undefined;
}

export function matchResult(rank: number, modeId: number, modes: readonly Mode[], players?: readonly { rank?: number }[]) {
  const mode = matchMode(modeId, modes);
  const kind = mode === 'pve' ? 'pve' : mode === 'individual' || mode === 'team' ? 'pvp' : 'unknown';
  if (mode !== 'pve' && mode !== 'individual' && mode !== 'unknown') {
    const [label, labelEn] = unrankedLabels[mode];
    return { kind, outcome: 'unknown', label, labelEn, caption: '无个人名次' };
  }
  const known = mode !== 'unknown' && validRank(rank) &&
    (mode !== 'individual' || !players || !!uniquePlacement(rank, players));
  const outcome = !known ? 'unknown' : rank === 1 ? 'win' : 'loss';
  const label = !known ? '—' : kind === 'pve' ? (outcome === 'win' ? '胜利' : '失败') : `#${rank}`;
  const caption = !known ? '结果未知' : kind === 'pve' ? '对局结果' : rank === 1 ? '第一名' : '最终名次';
  const labelEn = known && kind === 'pve' ? (outcome === 'win' ? 'Win' : 'Loss') : label;
  return { kind, outcome, label, labelEn, caption };
}

type PlayerId = string | number;
type Seat = { playerId?: PlayerId; pid?: PlayerId; rank?: number };
type Settlement = {
  modeId?: number;
  win?: boolean | number;
  players: readonly Seat[];
};

// A player UID can be an 18-digit string. Never round it to a JS number or
// substitute a seat index, a hero or a nickname for a missing identity.
function uid(value?: PlayerId) {
  if (typeof value === 'number' && !Number.isSafeInteger(value)) return;
  const s = String(value ?? '').trim();
  return /^\d{1,18}$/.test(s) ? s.replace(/^0+/, '') || undefined : undefined;
}

const seatId = (p: Seat) => uid(p.playerId ?? p.pid);

export function matchOwner<T extends Seat>(players: readonly T[], selfUid: PlayerId) {
  const owner = uid(selfUid);
  if (!owner) return;
  const seats = players.filter(p => seatId(p) === owner);
  return seats.length === 1 ? seats[0] : undefined;
}

/** Reconcile only the viewer's record. Keep the public settlement intact.
 * Missing fields on old reports cannot establish a contradiction. */
export function matchResultIssue(record: Match, modes: readonly Mode[], selfUid: PlayerId, settlement?: Settlement) {
  if (!settlement) return;
  const mode = matchMode(record.mapId, modes);
  const { modeId, win, players } = settlement;
  if (modeId != null && modeId !== record.mapId && mode !== 'unknown' && matchMode(modeId, modes) !== 'unknown') {
    return '战绩与结算的对局模式不一致';
  }
  if (!validRank(record.rank) || (mode !== 'pve' && mode !== 'individual')) return;
  const owner = uid(selfUid);
  const own = matchOwner(players, selfUid);
  if (owner && players.length && !own) {
    if (players.some(p => seatId(p) === owner)) return '结算中出现多个本人席位';
    if (players.every(seatId)) return '结算名单中未找到本人';
  }
  if (mode === 'pve') {
    if ((typeof win === 'boolean' || win === 0 || win === 1) && Boolean(win) !== (record.rank === 1)) {
      return '战绩与回放的通关结果不一致';
    }
    return;
  }
  if (!players.length) return;
  if (players.length < 2 || record.rank > players.length) return '结算席位不足，无法核实名次';
  const sameRank = players.filter(p => p.rank === record.rank);
  if (sameRank.length > 1) return '结算中有重复名次';
  if (!sameRank.length && players.every(p => p.rank != null && validRank(p.rank))) return '结算中未找到战绩名次';
  const occupant = sameRank.length ? seatId(sameRank[0]) : undefined;
  if ((owner && occupant && occupant !== owner) ||
      (own?.rank != null && validRank(own.rank) && own.rank !== record.rank)) {
    return '战绩名次与本人结算名次不一致';
  }
}

// Only affect the current page's personal statistics. Preserve source records
// for detail lookups, and keep disputed games in match counts and streak breaks.
export function matchReviewKey(platform: string | undefined, selfUid: PlayerId | undefined,
  record: Match & { time: number; heroId: number; replayId?: string }) {
  return JSON.stringify([platform, selfUid, record.time, record.heroId, record.mapId, record.replayId, record.rank]);
}

export function reviewedMatches<T extends Match>(records: readonly T[], issues: ReadonlyMap<T, string>) {
  return issues.size ? records.map(m => issues.has(m) ? { ...m, rank: 0 } : m) : records;
}

export function matchHistorySummary(records: readonly Match[], modes: readonly Mode[]) {
  let wins = 0, decidedMatches = 0, pvpMatches = 0, pvpRankSum = 0;
  for (const record of records) {
    const result = matchResult(record.rank, record.mapId, modes);
    if (result.outcome === 'unknown') continue;
    decidedMatches++;
    if (result.outcome === 'win') wins++;
    if (result.kind === 'pvp') { pvpMatches++; pvpRankSum += record.rank; }
  }
  return {
    wins, decidedMatches, pvpMatches,
    winRate: decidedMatches ? wins / decidedMatches * 100 : null,
    averagePvpRank: pvpMatches ? pvpRankSum / pvpMatches : null,
  };
}
