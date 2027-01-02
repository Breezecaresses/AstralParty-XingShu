import { matchResult } from './matchResults.ts';
import { matchMillis, newestFirst } from './matchTime.ts';

/**
 * 个人战绩分析：只依赖对局列表本身，启动器（本地/云端账号）和网页版（公开 UID 查询）共用。
 *
 * 注意：战绩接口里的 `mapId` 字段实际是「模式 ID」（与 matchResult / matchModeName 的用法一致）。
 */
export type StatsMatch = { time: number; rank: number; heroId: number; mapId: number; replayId?: string; mutators?: number[]; mapDifficultyId?: number };
type Mode = { id: number; group: number };

export type Outcome = 'win' | 'loss';

export interface GroupStats {
  /** 角色 ID 或模式 ID */
  id: number;
  /** 该分组内的全部场次（含结果未知的） */
  matches: number;
  /** 有明确胜负的场次 */
  decided: number;
  wins: number;
  /** 胜率（0–100），没有已知结果时为 null */
  winRate: number | null;
  /** PVP 平均名次，没有 PVP 对局时为 null */
  averagePvpRank: number | null;
  /** 最近一次使用的时间（与原始数据同单位） */
  lastPlayed: number;
}

export interface Streak { outcome: Outcome; length: number }

export interface PersonalStats {
  total: number;
  decided: number;
  wins: number;
  winRate: number | null;
  averagePvpRank: number | null;
  /** 最近一场有结果的对局开始往前数的连胜/连败；没有已知结果时为 null */
  currentStreak: Streak | null;
  longestWinStreak: number;
  /** 最近 N 场有结果的对局，按时间从旧到新排列，方便画走势 */
  recentForm: Outcome[];
  /** 和 recentForm 逐场对应。未知角色保留其位置。 */
  recentHeroIds: (number | null)[];
  /** 仅供本人跳转回放。保留缺少编号的位置，不序列化到分享名片。 */
  recentReplayIds: (string | undefined)[];
  /** 最近 N 场的胜率，用来和总胜率对比 */
  recentWinRate: number | null;
  /** 按场次从多到少排序 */
  byHero: GroupStats[];
  byMode: GroupStats[];
  /** PVP 名次分布：key 为名次（1、2、3、4…），value 为次数 */
  pvpRankCounts: Record<number, number>;
  /** 数据覆盖的时间范围（与原始数据同单位），没有对局时为 null */
  firstTime: number | null;
  lastTime: number | null;
}

const rate = (wins: number, decided: number) => (decided ? (wins / decided) * 100 : null);

/** 游戏官方的生涯统计（公开战绩接口的 `career` 字段） */
export type CareerSummary = { matches?: number; wins?: number };
export type CareerTotals = { matches: number; wins: number };

// Keep the two counters from a single snapshot. Missing wins do not mean zero wins.
export function careerTotals(value: CareerSummary | null | undefined): CareerTotals | undefined {
  const { matches, wins } = value ?? {};
  if (matches == null || wins == null || !Number.isSafeInteger(matches) || !Number.isSafeInteger(wins)
      || matches <= 0 || wins < 0 || wins > matches) return;
  return { matches, wins };
}

/** 官方生涯胜率（0–100）；没有场次或数据不合理时为 null */
export function careerWinRate(career: CareerSummary | null | undefined): number | null {
  const matches = career?.matches ?? 0;
  const wins = career?.wins ?? 0;
  if (!(matches > 0) || wins < 0 || wins > matches) return null;
  return rate(wins, matches);
}

type Groups = Map<number, { matches: number; decided: number; wins: number; pvp: number; rankSum: number; lastPlayed: number }>;

function addToGroup(groups: Groups, id: number, m: StatsMatch, r: ReturnType<typeof matchResult>) {
  let g = groups.get(id);
  if (!g) {
    // Records arrive newest first. Keep the original timestamp and unit.
    g = { matches: 0, decided: 0, wins: 0, pvp: 0, rankSum: 0, lastPlayed: m.time };
    groups.set(id, g);
  }
  g.matches++;
  if (r.outcome === 'unknown') return;
  g.decided++;
  if (r.outcome === 'win') g.wins++;
  if (r.kind === 'pvp') { g.pvp++; g.rankSum += m.rank; }
}

function groupStats(groups: Groups): GroupStats[] {
  return [...groups.entries()]
    .map(([id, g]) => ({
      id,
      matches: g.matches,
      decided: g.decided,
      wins: g.wins,
      winRate: rate(g.wins, g.decided),
      averagePvpRank: g.pvp ? g.rankSum / g.pvp : null,
      lastPlayed: g.lastPlayed,
    }))
    .sort((a, b) => b.matches - a.matches || matchMillis(b.lastPlayed) - matchMillis(a.lastPlayed));
}

export function personalStats(records: readonly StatsMatch[], modes: readonly Mode[], recentCount = 10): PersonalStats {
  // 不假设接口返回的顺序，统一按时间从新到旧排
  const sorted = newestFirst(records);
  const heroes: Groups = new Map();
  const byMode: Groups = new Map();
  // These summaries have no settlement player list. Within this call only,
  // mode and rank completely determine the result, including unknown ranks.
  const results = new Map<number, Map<number, ReturnType<typeof matchResult>>>();

  let wins = 0, decided = 0, pvp = 0, rankSum = 0;
  const pvpRankCounts: Record<number, number> = {};
  // Keep the entire match together across unknown outcomes, truncation and reversal.
  const recent: { outcome: Outcome; heroId: number | null; replayId?: string }[] = [];
  const limit = Math.max(0, Math.trunc(recentCount));
  let longestWinStreak = 0, run = 0;
  let currentStreak: Streak | null = null;
  let currentEnded = false;
  for (const m of sorted) {
    let ranks = results.get(m.mapId);
    if (!ranks) {
      ranks = new Map();
      results.set(m.mapId, ranks);
    }
    let r = ranks.get(m.rank);
    if (!r) {
      r = matchResult(m.rank, m.mapId, modes);
      ranks.set(m.rank, r);
    }
    addToGroup(heroes, m.heroId, m, r);
    addToGroup(byMode, m.mapId, m, r);
    // Unknown matches stay out of rates/form, but cannot bridge two streaks.
    // currentStreak still begins with the most recent *known* outcome.
    if (r.outcome === 'unknown') {
      run = 0;
      if (currentStreak) currentEnded = true;
      continue;
    }
    decided++;
    const outcome: Outcome = r.outcome === 'win' ? 'win' : 'loss';
    if (recent.length < limit) {
      const heroId = Number.isSafeInteger(m.heroId) && m.heroId > 0 && m.heroId <= 1_000_000 ? m.heroId : null;
      recent.push({ outcome, heroId, replayId: m.replayId });
    }
    if (!currentStreak) currentStreak = { outcome, length: 1 };
    else if (!currentEnded && currentStreak.outcome === outcome) currentStreak.length++;
    else currentEnded = true;
    run = outcome === 'win' ? run + 1 : 0;
    longestWinStreak = Math.max(longestWinStreak, run);
    if (outcome === 'win') wins++;
    if (r.kind === 'pvp') {
      pvp++;
      rankSum += m.rank;
      pvpRankCounts[m.rank] = (pvpRankCounts[m.rank] ?? 0) + 1;
    }
  }

  recent.reverse();
  const recentWins = recent.filter(m => m.outcome === 'win').length;

  return {
    total: sorted.length,
    decided,
    wins,
    winRate: rate(wins, decided),
    averagePvpRank: pvp ? rankSum / pvp : null,
    currentStreak,
    longestWinStreak,
    recentForm: recent.map(m => m.outcome),
    recentHeroIds: recent.map(m => m.heroId),
    recentReplayIds: recent.map(m => m.replayId),
    recentWinRate: rate(recentWins, recent.length),
    byHero: groupStats(heroes),
    byMode: groupStats(byMode),
    pvpRankCounts,
    firstTime: sorted.length ? sorted[sorted.length - 1].time : null,
    lastTime: sorted.length ? sorted[0].time : null,
  };
}
