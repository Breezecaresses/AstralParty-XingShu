import type { Level } from './address.ts';

/** 数据统计读回来的一份。字段名是接口定的；接口给了、页面用不上的没有写在这里。 */
export interface Stats {
  generatedAt: string;
  cacheTtlSeconds: number;
  filters?: object;
  overview: Overview;
  heroes: Hero[];
  maps: GameMap[];
  /** 不受地图、难度影响的地图清单，下拉框用。旧接口没有。 */
  mapDifficultyMatrix?: GameMap[];
  availableMonths?: Month[];
  chips: Chip[];
  synergies: Pair[];
  dailyTrend: Day[];
  /** 地图畸变统计（与当前地图/难度/时间范围同步，不受 mutator 筛选收窄，便于切换）。旧接口没有。 */
  mutators?: MutatorStat[];
}

export interface MapDifficultyVariant {
  mapDifficultyId: number;
  matches: number;
  picks: number;
  wins: number;
  winRate: number | null;
  avgTurns: number | null;
  avgDeaths: number | null;
}

export interface MutatorHero {
  heroId: number;
  name: string;
  picks: number;
  winRate: number | null;
}

export interface MutatorStat {
  mutatorId: number;
  matches: number;
  picks: number;
  appearanceRate: number;
  wins: number;
  winRate: number | null;
  winRateDelta: number | null;
  giveUpRate: number | null;
  deepSamples: number;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  avgHealing: number | null;
  topHeroes: MutatorHero[];
}

export interface Overview {
  /** 去掉重复以后有几局。 */
  uniqueMatches: number;
  /** 有完整回放的局数：伤害、轮数这些只在这里面算。 */
  deepSampleMatches: number;
  /** 看到过正在进行的房间：攻击力、生命值这些只在这里面算。 */
  liveRoomsCount: number;
  chipSamplePlayers: number;
  overallWinRate: number;
  overallGiveUpRate: number;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  avgTaken?: number | null;
  avgHealing?: number | null;
  avgKills?: number | null;
  avgTransfer: number | null;
  avgGold?: number | null;
  avgMovement?: number | null;
  avgMaxHit?: number | null;
  avgDiceSix?: number | null;
  avgAttack: number | null;
  avgDefense?: number | null;
  avgMaxHp?: number | null;
  /** 秒。 */
  earliestMatchAt: number | null;
  latestMatchAt: number | null;
  /** 不跟着模式、难度变，只跟着地图和时间变。 */
  modeBreakdown: { coop: number; pvp: number; other: number };
  /** 合作局分难度各有几局，没有记录难度的也在里面。 */
  difficultySummary?: LevelRow[];
  slotTotals: Array<{ slot: number; picks: number; winRate: number | null }>;
  /** 出场次数到这个数，胜率才有参考价值。 */
  recommendedMinMatches: number;
  /** 已提取地图畸变信息的对局数与人次（未应用 mutator 筛选前的范围）。旧接口没有。 */
  mutatorSampleMatches?: number;
  mutatorSamplePicks?: number;
  /** 魔法学院等分变体地图的路线拆分（如 8201201 / 8201202）。旧接口没有。 */
  mapDifficultyVariants?: MapDifficultyVariant[];
}

export interface LevelRow {
  key: Level;
  matches: number;
  winRate: number | null;
  giveUpRate: number | null;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
}

export interface Seat {
  /** 0 是 1 号位。 */
  slot: number;
  picks: number;
  winRate: number | null;
  /** 这个角色有百分之几坐这个位子。 */
  share: number;
}

export interface ChipUse {
  chipId: number;
  name: string;
  quality: string;
  tag: string;
  desc: string;
  count: number;
  pickRate: number;
}

export interface Hero {
  heroId: number;
  name: string;
  slang: string;
  aliases: string[];
  matches: number;
  picks: number;
  /** 每 100 局里有几局见得到。 */
  matchPresenceRate: number;
  winRate: number | null;
  giveUpRate: number | null;
  /** 在有完整回放的对局里出场几次，在看到过的房间里见过几次。旧接口没有。 */
  deepSamples?: number;
  liveSamples?: number;
  goldSamples?: number;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  avgTaken: number | null;
  avgHealing: number | null;
  avgKills: number | null;
  avgTransfer: number | null;
  avgMovement: number | null;
  avgMaxHit: number | null;
  avgDiceSix: number | null;
  avgAttack: number | null;
  avgDefense: number | null;
  avgMaxHp: number | null;
  /** 结算时手里的星币。 */
  avgGold: number | null;
  slotStats: Seat[];
  difficultyStats?: Array<{ key: Level; picks: number; winRate: number | null }>;
  topChips: ChipUse[];
  /** 收录到的玩家生涯里的总数，不受任何条件影响。拥有和最终突破只在同步过游戏数据的账号里算。 */
  career: { fightCount: number; ownedRate: number; breakthroughRate: number };
}

interface Seen {
  heroId: number;
  name: string;
  count: number;
}

export interface MapLevel {
  key: Level;
  matchCount: number;
  winRate: number | null;
}

export interface GameMap {
  arenaId: number;
  name: string;
  /** 打完的局数。 */
  matchCount: number;
  coopMatchCount?: number;
  pvpMatchCount?: number;
  winRate: number | null;
  avgTurns?: number | null;
  difficultyBreakdown?: Partial<Record<Level, number>>;
  difficultyDetails?: MapLevel[];
  topHeroes: Seen[];
}

export interface Month {
  /** YYYY-MM */
  month: string;
  matches: number;
  winRate: number | null;
  giveUpRate: number | null;
  difficultyBreakdown?: Partial<Record<Level, number>>;
}

export interface Chip extends ChipUse {
  topHeroes: Seen[];
}

export interface Pair {
  heroA: number;
  nameA: string;
  heroB: number;
  nameB: string;
  matches: number;
  /** 玩家对战里只有一个人能赢，这里总是 0。 */
  winRate: number;
  /** 每 100 局里有几局是这两个一起。 */
  pickRate: number;
}

export interface Day {
  date: string;
  matches: number;
  winRate: number | null;
  giveUpRate: number | null;
  difficulties?: Partial<Record<Level, number>>;
  /** 按月份看时，这个月里还没到的日子。 */
  isFuture?: boolean;
}
