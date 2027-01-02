/** 数据统计上的数字、排法和说法。只有计算，好写测试。 */

import { holds } from '../mods/pinyin.ts';
import { unitOf } from '../unit.ts';
import type { Level, MapSort, Slot, Sort, Wire } from './address.ts';
import type { ChipUse, Day, GameMap, Hero, LevelRow, Month, Overview, Pair, Seat, Stats } from './types.ts';

export { unitOf };

/** 一千以上加逗号。 */
export const say = (n: number) => Math.round(n).toLocaleString('en-US');

/** 英文里带着名词的数量，只有一个时不写复数。 */
export const counted = (n: number, one: string, many = `${one}s`) => `${say(n)} ${Math.round(n) === 1 ? one : many}`;
/** 英文里的几局。 */
export const matchesOf = (n: number) => counted(n, 'match', 'matches');

/** 百分之几。 */
export const pct = (rate: number) => `${Math.round(rate * 10) / 10}%`;

/** 平均数：大的写整数，小的留一两位。 */
export const mean = (n: number) => (Math.abs(n) >= 100 ? say(n) : String(Math.round(n * 100) / 100));

/** 名字里点号后面的不写：“多萝西·海兹”写成“多萝西”。 */
export const shortName = (name: string) => name.split('·')[0].trim() || name;

/** 地图正好反过来：“星趴·梦想号”要紧的是后半截。 */
export const mapName = (name: string) => name.replace(/^星趴·/u, '');

/** 几号位。前后各两个的写在一起。 */
export function seatName(slot: Exclude<Slot, 'all'>, zh: boolean): string {
  if (slot === 'front') return zh ? '1、2 号位' : 'Seats 1 and 2';
  if (slot === 'back') return zh ? '3、4 号位' : 'Seats 3 and 4';
  return zh ? `${Number(slot) + 1} 号位` : `Seat ${Number(slot) + 1}`;
}

/** 看的全是玩家对战。那里没有一起输赢，接口给的“胜率”是第一名的比例。 */
export const isFight = ({ mode }: Pick<Wire, 'mode'>, { modeBreakdown: { coop, pvp, other } }: Pick<Overview, 'modeBreakdown'>) =>
  mode === 'pvp' || (mode === 'all' && !coop && !other && pvp > 0);

/**
 * 某一天、某个月写不写胜率。levels 是那时每种难度各有几局，合作局都在里面（没有记录难度的也算一种）。
 * mixed 是里面可能有玩家对战：这样又一局合作都没有的，接口给的是第一名的比例，不写。旧接口不分难度的，当有合作局。
 */
export const isRated = (levels: Partial<Record<Level, number>> | undefined, mixed: boolean) => !mixed || !levels || Object.values(levels).some((n) => n > 0);

/* -- 难度 ------------------------------------------------------------------------- */

const LEVEL_WORDS: Record<Level, readonly [string, string]> = {
  extreme: ['极限', 'Extreme'],
  crazy: ['疯狂', 'Insane'],
  nightmare: ['噩梦', 'Nightmare'],
  hard: ['困难', 'Hard'],
  normal: ['普通', 'Normal'],
  unknown: ['没有记录难度', 'No difficulty recorded'],
};
export const levelName = (level: Level, zh: boolean) => LEVEL_WORDS[level][zh ? 0 : 1];

/** 从难到易。 */
export const HARD_FIRST: readonly Level[] = ['extreme', 'crazy', 'nightmare', 'hard', 'normal'];

/** 五种难度，从难到易，固定都在：极限是限时开启的，平时一局都没有，也要看得到有它。分难度的对局一局都没有时是空的。 */
export function levelRows(rows: readonly LevelRow[] = []): LevelRow[] {
  const known = HARD_FIRST.map((key) => rows.find((row) => row.key === key) ?? { key, matches: 0, winRate: null, giveUpRate: null, avgTurns: null, avgDeaths: null, avgDamage: null });
  return known.some(({ matches }) => matches > 0) ? known : [];
}

/* -- 每 100 局里有几局 --------------------------------------------------------------- */

/** 太少见的换成每 1,000 局、每 10,000 局，免得写出“每 100 局里有 0 局”，或者把 1.5 写成 2。 */
export function often(rate: number): { of: number; n: number } {
  for (const every of [100, 1000]) {
    if (rate >= 200 / every) return { of: every, n: Math.min(every, Math.round((rate * every) / 100)) };
  }
  return { of: 10_000, n: rate > 0 ? Math.max(1, Math.round(rate * 100)) : 0 };
}

/** 放在句子里：“每 100 局里有 26 局”。 */
export function oftenSaid(rate: number, zh: boolean): string {
  const { of, n } = often(rate);
  return zh ? `每 ${say(of)} 局里有 ${say(n)} 局` : `${say(n)} of every ${say(of)} matches`;
}

/** 一百格里各占几格：合计正好是分到的格数，有就至少一格。 */
export function shares(counts: readonly number[], of = 100): number[] {
  const total = counts.reduce((sum, n) => sum + n, 0);
  if (!total) return counts.map(() => 0);
  const cells = counts.map((n) => (n ? Math.max(1, Math.round((n / total) * of)) : 0));
  // 四舍五入差出来的几格，由最多的那一份补上。
  const most = cells.indexOf(Math.max(...cells));
  cells[most] += of - cells.reduce((sum, n) => sum + n, 0);
  return cells;
}

/* -- 角色怎么排 --------------------------------------------------------------------- */

export const valueOf = (hero: Hero, sort: Sort): number | null => (sort === 'careerFights' ? hero.career.fightCount : hero[sort]);

/** 数次数的几项，出场少就是少；其余是比例和平均数，样本太少的不能当真。 */
export const isCount = (sort: Sort) => sort === 'picks' || sort === 'careerFights';

/** 每一局都有的比例类指标（按总场次门槛判断是否稳定）。 */
const IN_ALL: ReadonlySet<Sort | Fact> = new Set<Sort | Fact>(['winRate', 'giveUpRate']);
/** 只在看到过的、正在进行的房间里才有的几项。其余平均数只在有完整回放或结算记录的对局里算。 */
const IN_ROOMS: ReadonlySet<Sort | Fact> = new Set<Sort | Fact>(['avgAttack', 'avgDefense', 'avgMaxHp']);
/** 回放、房间与单局平均指标，不到这么多次的，平均数只能参考。 */
export const FEW_SAMPLES = 30;

/** 这个角色的这一项，样本是不是太少。胜率/中途离开看出场够不够 floor 次；每局平均指标统一按 30 次门槛判断。 */
function fewOf(hero: Hero, key: Sort | Fact, floor: number): boolean {
  if (key === 'picks' || key === 'careerFights') return false;
  if (IN_ALL.has(key)) return hero.picks < floor;
  if (key === 'avgGold') return (hero.goldSamples ?? hero.picks) < FEW_SAMPLES;
  const seen = IN_ROOMS.has(key) ? hero.liveSamples : hero.deepSamples;
  return seen === undefined ? hero.picks < floor : seen < FEW_SAMPLES;
}

/** 清单上的分界：下面这些为什么只能参考。 */
export function cutSaid(sort: Sort, floor: number, zh: boolean): string {
  if (IN_ALL.has(sort)) return zh ? `出场不到 ${say(floor)} 次的，数字仅供参考` : `Fewer than ${say(floor)} picks: a rough guide only`;
  if (sort === 'avgGold') return zh ? `有结算星币记录的出场不到 ${FEW_SAMPLES} 次的，数字仅供参考` : `Fewer than ${FEW_SAMPLES} picks with end-of-match coins: a rough guide only`;
  if (IN_ROOMS.has(sort)) return zh ? `在进行中的房间里见过不到 ${FEW_SAMPLES} 次的，数字仅供参考` : `Seen in play fewer than ${FEW_SAMPLES} times: a rough guide only`;
  return zh ? `有完整回放的出场不到 ${FEW_SAMPLES} 次的，数字仅供参考` : `Fewer than ${FEW_SAMPLES} picks with a full replay: a rough guide only`;
}

/** 这一项全部角色合起来的平均。数次数的两项没有平均。 */
export function averageOf(overview: Overview, sort: Sort): number | null {
  if (sort === 'picks' || sort === 'careerFights') return null;
  if (sort === 'winRate') return overview.overallWinRate;
  if (sort === 'giveUpRate') return overview.overallGiveUpRate;
  return overview[sort] ?? null;
}

export interface Placed {
  hero: Hero;
  /** 正在排的这一项，样本太少，只能参考。数次数的没有这回事。 */
  few: boolean;
  /** 出场太少，胜率只能参考。不管按什么排，胜率那一列都在。 */
  rough: boolean;
}

/** 排好的角色。按比例和平均数排时，样本太少的放到最后；没有这一项的更后。一次都没出场的不列。 */
export function ranked(heroes: readonly Hero[], sort: Sort, up: boolean, floor: number): Placed[] {
  return heroes
    .filter((hero) => (sort === 'careerFights' ? hero.career.fightCount : hero.picks) > 0)
    .map((hero) => ({ hero, few: fewOf(hero, sort, floor), rough: hero.picks < floor, value: valueOf(hero, sort) }))
    .sort((a, b) => {
      if (a.few !== b.few) return a.few ? 1 : -1;
      if ((a.value === null) !== (b.value === null)) return a.value === null ? 1 : -1;
      return ((a.value ?? 0) - (b.value ?? 0)) * (up ? 1 : -1) || b.hero.picks - a.hero.picks || a.hero.heroId - b.hero.heroId;
    })
    .map(({ hero, few, rough }) => ({ hero, few, rough }));
}

/** 名字和玩家的叫法都认，拼音也认：输入法里还没选字的时候，就能先列出来。用叫法找到的，把那个叫法一起给出来。 */
export function findHeroes(rows: readonly Placed[], query: string): (Placed & { called?: string })[] {
  if (!query.trim()) return [...rows];
  return rows.flatMap((row) => {
    if (holds(row.hero.name, query)) return [row];
    const called = [row.hero.slang, ...row.hero.aliases].find((name) => name && holds(name, query));
    return called ? [{ ...row, called }] : [];
  });
}

/** 玩家还怎么叫这个角色：名字里已经有的不算。 */
export const nicknames = ({ name, aliases }: Pick<Hero, 'name' | 'aliases'>) => aliases.filter((called) => !name.includes(called)).slice(0, 3);

/* -- 刻度 ------------------------------------------------------------------------- */

/** 几格是满的，最后一格填百分之几。填得太少的看不出来，不画。 */
export function squaresOf(n: number, unit: number): { full: number; part: number } {
  let full = Math.floor(n / unit);
  let part = Math.round((n / unit - full) * 100);
  if (part >= 97) [full, part] = [full + 1, 0];
  // 填得太少看不出来：前面有满格的就不画，一格都没有的至少画一点。
  if (part < 8) part = full || !n ? 0 : 8;
  return { full, part };
}

/** 一条线从几到几：两头取整。比例不超出 0 到 100。 */
export function lineOf(values: readonly number[], rate: boolean): [number, number] {
  if (!values.length) return [0, rate ? 100 : 1];
  const [low, high] = [Math.min(...values), Math.max(...values)];
  const rough = Math.max(high - low, Math.abs(high) * 0.02, 0.01) / 3;
  const ten = 10 ** Math.floor(Math.log10(rough));
  const step = [1, 2, 5, 10].map((n) => n * ten).find((n) => n >= rough) ?? rough;
  const tidy = (n: number) => Number(n.toFixed(6));
  let from = tidy(Math.floor(low / step + 1e-9) * step);
  let to = tidy(Math.ceil(high / step - 1e-9) * step);
  // 只有一个数时也要有长短。
  if (to <= from) to = tidy(from + step);
  if (rate && to > 100) [from, to] = [Math.min(from, tidy(100 - step)), 100];
  return [Math.max(0, from), to];
}

/** 一排角色怎么画：数次数的，一格是 unit 次，最多 of 格；别的画在一条线上，从 line[0] 到 line[1]，平均在 average。 */
export interface Scale {
  unit: number;
  of: number;
  line: [number, number];
  average: number | null;
  /** 一个角色都没有这一项，线的两头没有数可写。 */
  empty: boolean;
}

export function scaleOf(rows: readonly Placed[], sort: Sort, overview: Overview, most: number): Scale {
  const valuesOf = (some: readonly Placed[]) => some.flatMap(({ hero }) => valueOf(hero, sort) ?? []);
  // 样本太少的忽高忽低，刻度不照它们定。
  const solid = valuesOf(rows.filter(({ few }) => !few));
  const values = solid.length ? solid : valuesOf(rows);
  const top = Math.max(1, ...values);
  const unit = unitOf(top, most);
  return { unit, of: Math.ceil(top / unit), line: lineOf(values, sort === 'winRate' || sort === 'giveUpRate'), average: averageOf(overview, sort), empty: !values.length };
}

/** 在线上的什么位置，0 到 100。 */
export const spot = (value: number, [from, to]: readonly [number, number]) => Math.min(100, Math.max(0, ((value - from) / (to - from)) * 100));

/** 深浅五档：超过几条线就是第几档。 */
export const shade = (value: number, lines: readonly number[]) => lines.filter((line) => value >= line).length;
/** 一个角色有几成坐这个位子。 */
export const SEAT_LINES = [8, 22, 40, 58] as const;
/** 每 100 局输几局。 */
export const LOST_LINES = [1, 2.5, 4, 6] as const;

/** 这一项在所有角色里排第几，只和样本够的比。自己样本太少，或者没有第二个够的，不排，place 是 0。 */
export function placeOf(heroes: readonly Hero[], hero: Hero, key: Fact, floor: number): { place: number; all: number[] } | null {
  const mine = hero[key];
  if (mine === null || mine === undefined) return null;
  const valuesOf = (some: readonly Hero[]) => some.flatMap((one) => (one.picks > 0 && one[key] !== null ? [one[key] as number] : []));
  const solid = valuesOf(heroes.filter((one) => !fewOf(one, key, floor)));
  if (solid.length < 2) return { place: 0, all: valuesOf(heroes) };
  return { place: fewOf(hero, key, floor) ? 0 : solid.filter((value) => value > mine).length + 1, all: solid };
}

/** 一个角色的页上，和其他角色比的十四项。 */
export type Fact = 'avgDamage' | 'avgMaxHit' | 'avgKills' | 'avgTaken' | 'avgHealing' | 'avgDeaths' | 'avgTransfer' | 'avgGold' | 'avgMovement' | 'avgDiceSix' | 'avgTurns' | 'avgAttack' | 'avgDefense' | 'avgMaxHp';

/* -- 每天 ------------------------------------------------------------------------- */

/** none 是不分难度的：玩家对战，和没有记录难度的几局。 */
export type Layer = Level | 'none';
export const LAYERS: readonly Layer[] = [...HARD_FIRST, 'none'];

const DAY = 86_400_000;

/**
 * 接口只给有对局的日子。中间空着的补上，图上挨着的才是挨着的两天；头尾隔得太远的不补，不然图上几乎全是空的。
 * 还没到的日子去掉。near 是只看近几天：接口从这一刻往回数，会多给出半个头一天，也去掉。
 */
export function daysOf(trend: readonly Day[], near = 0): Day[] {
  const known = trend.filter(({ isFuture }) => !isFuture).sort((a, b) => (a.date < b.date ? -1 : 1));
  if (!known.length) return known;
  const last = Date.parse(known[known.length - 1].date);
  const days = near ? known.filter(({ date }) => last - Date.parse(date) < near * DAY) : known;
  const first = Date.parse(days[0].date);
  const count = Math.round((last - first) / DAY) + 1;
  if (count > 92) return days;
  const by = new Map(days.map((day) => [day.date, day]));
  return Array.from({ length: count }, (_, i) => {
    const date = new Date(first + i * DAY).toISOString().slice(0, 10);
    return by.get(date) ?? { date, matches: 0, winRate: null, giveUpRate: null };
  });
}

/** 那天每种难度各有几局。合计就是那天的局数。 */
export function layersOf({ matches, difficulties = {} }: Pick<Day, 'matches' | 'difficulties'>): Record<Layer, number> {
  const parts = { none: 0 } as Record<Layer, number>;
  let sum = 0;
  for (const key of HARD_FIRST) sum += parts[key] = difficulties[key] ?? 0;
  parts.none = Math.max(0, matches - sum);
  parts.unknown = 0;
  return parts;
}

/** none 那一层里都是什么，就叫什么：没有记录难度的合作局，本来就不分难度的对局，或者两样都有。 */
export function noneName(days: readonly Day[], zh: boolean): string {
  const lostOf = ({ difficulties }: Day) => difficulties?.unknown ?? 0;
  const lost = days.some((day) => lostOf(day) > 0);
  const free = days.some((day) => layersOf(day).none > lostOf(day));
  if (lost && free) return zh ? '其他' : 'Other';
  return lost ? levelName('unknown', zh) : zh ? '不分难度' : 'No difficulty';
}

/** 一座楼里从下往上每一格是哪种难度。有对局的日子至少一格。 */
export function towerOf(day: Pick<Day, 'matches' | 'difficulties'>, unit: number): Layer[] {
  const parts = layersOf(day);
  const total = LAYERS.reduce((sum, key) => sum + parts[key], 0);
  if (!total) return [];
  const height = Math.max(1, Math.round(total / unit));
  const cells: Layer[] = [];
  let [layer, top] = [0, parts[LAYERS[0]]];
  for (let i = 0; i < height; i += 1) {
    // 这一格的正中间落在哪一层，就算哪一层。
    while (((i + 0.5) / height) * total > top && layer < LAYERS.length - 1) top += parts[LAYERS[++layer]];
    cells.push(LAYERS[layer]);
  }
  return cells;
}

/** 一层几格、一格几局、最高的几层。日子多了楼就窄一点，只有几天的宽一点。 */
export function cityOf(days: readonly Pick<Day, 'matches'>[], slim: boolean): { wide: number; unit: number; rows: number } {
  const wide = slim ? (days.length > 14 ? 1 : 3) : days.length > 62 ? 1 : days.length > 31 ? 2 : days.length > 14 ? 3 : days.length > 8 ? 6 : 10;
  const most = Math.max(0, ...days.map((day) => day.matches));
  const unit = unitOf(most, wide * 24);
  return { wide, unit, rows: Math.max(1, Math.ceil(Math.round(most / unit) / wide)) };
}

/** 接口给的是 2026-12-03 这样的字。 */
export function dayName(date: string, zh: boolean): string {
  const [year, month, day] = date.split('-').map(Number);
  if (zh) return `${month} 月 ${day} 日`;
  return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString('en-US', { month: 'short', day: 'numeric', timeZone: 'UTC' });
}

/** short 是英文里月份写三个字母。 */
export function monthName(month: string, zh: boolean, short = false): string {
  const [year, number] = month.split('-').map(Number);
  if (zh) return `${year} 年 ${number} 月`;
  return new Date(Date.UTC(year, number - 1, 1)).toLocaleDateString('en-US', { month: short ? 'short' : 'long', year: 'numeric', timeZone: 'UTC' });
}

/** 图下面写哪几天：每个月的头一天写月份，中间隔几天写一个；快到月底的不写，免得和下个月挤在一起。 */
export function ticksOf(days: readonly Pick<Day, 'date'>[], zh: boolean, slim: boolean): string[] {
  const few = days.length < (slim ? 9 : 15);
  const every = days.length > 62 ? 0 : slim ? 10 : 5;
  const monthAt = (i: number) => days[i]?.date.slice(0, 7);
  return days.map(({ date }, i) => {
    const [year, month, day] = date.split('-').map(Number);
    // 只有几天的，每天都写；头一天和换了月份的带上月份，两个挨着时只写后面那个。
    if (few) return (i ? monthAt(i) !== monthAt(i - 1) : !days[1] || monthAt(1) === monthAt(0)) ? dayName(date, zh) : String(day);
    const name = zh ? `${month} 月` : new Date(Date.UTC(year, month - 1, 1)).toLocaleDateString('en-US', { month: 'short', timeZone: 'UTC' });
    // 开头那天离下个月还远，才在开头写月份。
    if (i === 0) return monthAt(3) === monthAt(0) ? name : '';
    if (monthAt(i) !== monthAt(i - 1)) return name;
    return every && day % every === 0 && day <= 28 && i > 2 ? String(day) : '';
  });
}

/** 这张图画的是哪几天。近 90 天的，接口只给最近 30 天，给不全就写头尾两天。 */
export function cityTitle(days: readonly Pick<Day, 'date'>[], { days: near, month }: Pick<Wire, 'days' | 'month'>, zh: boolean): string {
  if (month) return zh ? `${monthName(month, true)}，每天打了多少局` : `Matches per day in ${monthName(month, false)}`;
  if (near && days.length >= near) return zh ? `近 ${near} 天，每天打了多少局` : `Matches per day, last ${near} days`;
  const [first, last] = [days[0].date, days[days.length - 1].date];
  if (first === last) return zh ? `${dayName(first, true)}打了多少局` : `Matches on ${dayName(first, false)}`;
  return zh ? `${dayName(first, true)}到 ${dayName(last, true)}，每天打了多少局` : `Matches per day, ${dayName(first, false)} to ${dayName(last, false)}`;
}

/* -- 地图 ------------------------------------------------------------------------- */

/** 分难度的合作地图，和不分难度的（玩家对战、限时玩法），各一张清单。一局都没打完的不列。 */
export function splitMaps(maps: readonly GameMap[]): { coop: GameMap[]; other: GameMap[] } {
  const by = maps.filter((map) => map.matchCount > 0).sort((a, b) => b.matchCount - a.matchCount || a.arenaId - b.arenaId);
  const coop = by.filter((map) => HARD_FIRST.some((level) => cellOf(map, level)));
  return { coop, other: by.filter((map) => !coop.includes(map)) };
}

export const cellOf = (map: GameMap, level: Level) => map.difficultyDetails?.find((one) => one.key === level && one.matchCount > 0);

/** 不到这么多局，胜率只能参考。 */
export const FEW_MATCHES = 100;

/** 按局数排，或者按某种难度的胜率排：局数太少、只能参考的在后面，没有这种难度的在最后。 */
export function rankMaps(maps: readonly GameMap[], rank: MapSort, up: boolean): readonly GameMap[] {
  if (rank === 'picks') return up ? [...maps].reverse() : maps;
  const rows = maps.map((map) => {
    const cell = cellOf(map, rank);
    const rate = cell?.winRate ?? null;
    return { map, rate: rate ?? 0, last: !cell || rate === null ? 2 : cell.matchCount < FEW_MATCHES ? 1 : 0 };
  });
  return rows.sort((a, b) => a.last - b.last || (up ? a.rate - b.rate : b.rate - a.rate)).map(({ map }) => map);
}

/** 同一个难度下，最难通关的那张地图。打得最多的那个难度才比，局数太少的不比。 */
export function hardestMap(maps: readonly GameMap[]): { map: GameMap; level: Level; lost: number } | null {
  const sums = HARD_FIRST.map((level) => ({ level, n: maps.reduce((sum, map) => sum + (cellOf(map, level)?.matchCount ?? 0), 0) }));
  const { level } = sums.reduce((a, b) => (b.n > a.n ? b : a));
  const rows = maps.flatMap((map) => {
    const cell = cellOf(map, level);
    return cell && cell.matchCount >= FEW_MATCHES && cell.winRate !== null ? [{ map, level, lost: 100 - cell.winRate }] : [];
  });
  return rows.length > 1 ? rows.reduce((a, b) => (b.lost > a.lost ? b : a)) : null;
}

/** 地图下拉框：选了难度，按那个难度的局数排。 */
export function mapChoices(stats: Pick<Stats, 'maps' | 'mapDifficultyMatrix'>, level: Level | 'all'): { id: number; name: string }[] {
  const count = (map: GameMap) => (level === 'all' ? map.matchCount : map.difficultyBreakdown?.[level] ?? map.matchCount);
  return [...(stats.mapDifficultyMatrix ?? stats.maps)]
    .filter((map) => map.matchCount > 0)
    .sort((a, b) => count(b) - count(a) || b.matchCount - a.matchCount)
    .map(({ arenaId, name }) => ({ id: arenaId, name: mapName(name) }));
}

/* -- 号位 ------------------------------------------------------------------------- */

const seatOf = (hero: Hero, slot: number): Seat => hero.slotStats.find((seat) => seat.slot === slot) ?? { slot, picks: 0, winRate: null, share: 0 };
export const seatsOf = (hero: Hero): Seat[] => [0, 1, 2, 3].map((slot) => seatOf(hero, slot));

/** 四个号位的整数百分比：加起来恒为 100%，不会四舍五入出 101%。 */
export const seatPercents = (seats: readonly Pick<Seat, 'picks' | 'share'>[]): number[] => {
  const byPicks = seats.map(({ picks }) => picks);
  if (byPicks.some((n) => n > 0)) return shares(byPicks, 100);
  return shares(seats.map(({ share }) => share), 100);
};

/** 坐这个位子坐得最多的在前。没坐过的不列。 */
export const bySeat = (heroes: readonly Hero[], slot: number) => heroes
  .filter((hero) => seatOf(hero, slot).picks > 0)
  .sort((a, b) => seatOf(b, slot).picks - seatOf(a, slot).picks || a.heroId - b.heroId);

/* -- 组合和筹码 --------------------------------------------------------------------- */

/** 接口只给局数最多的 16 对，和胜率最高的 16 对，混在一起。 */
export const MOST_PAIRS = 16;

/** 局数最多的，或者胜率最高的那 16 对。两份混在一起的，再往后就排不准了。 */
export const byPair = (pairs: readonly Pair[], rate: boolean) => [...pairs]
  .sort((a, b) => (rate ? b.winRate - a.winRate || b.matches - a.matches : b.matches - a.matches || b.winRate - a.winRate))
  .slice(0, MOST_PAIRS);

/** 和这个角色一起上场的，最多的在前。只在局数最多的 16 对里找。 */
export const matesOf = (pairs: readonly Pair[], id: number) => byPair(pairs, false)
  .filter(({ heroA, heroB }) => heroA === id || heroB === id)
  .map(({ heroA, heroB, nameA, nameB, matches, winRate }) => ({ id: heroA === id ? heroB : heroA, name: heroA === id ? nameB : nameA, matches, winRate }));

export type ChipKind = 'Generic' | 'Attack' | 'Defense' | 'Support' | 'Card';
const KIND_WORDS: Record<ChipKind, readonly [string, string]> = {
  Generic: ['通用', 'General'],
  Attack: ['攻击', 'Attack'],
  Defense: ['防御', 'Defense'],
  Support: ['辅助', 'Support'],
  Card: ['卡牌', 'Card'],
};
export const CHIP_KINDS = Object.keys(KIND_WORDS) as ChipKind[];
/** 同一类，接口以前写 Tank，现在写 Defense。 */
export const kindOf = (tag: string): ChipKind => (tag === 'Tank' ? 'Defense' : CHIP_KINDS.includes(tag as ChipKind) ? (tag as ChipKind) : 'Generic');
export const kindName = (kind: ChipKind, zh: boolean) => KIND_WORDS[kind][zh ? 0 : 1];

export const QUALITIES = ['金', '紫', '蓝'] as const;
export const qualityName = (quality: string, zh: boolean) => (zh ? quality : ({ 金: 'Gold', 紫: 'Purple', 蓝: 'Blue' } as Record<string, string>)[quality] ?? quality);

export const chipsLike = <T extends Pick<ChipUse, 'quality' | 'tag'>>(chips: readonly T[], quality: string, kind: string) => chips.filter((chip) => (!quality || chip.quality === quality) && (!kind || kindOf(chip.tag) === kind));

/** 说明里的小图标换成游戏里的叫法（据 2026-12-13 的游戏配置表，回放页用的是同一份），其余标记去掉。 */
const ICONS: Record<string, string> = { kva0b0: '治愈', kva0b1: '标记', kva0b2: '星光', y4hks8r: '充能' };
export function chipText(text: string): string {
  return text
    .replace(/<img[^>]*ui:\/\/\w{8}(\w+)[^>]*>/giu, (_, id: string) => ICONS[id] ?? '')
    .replace(/<[^>]*>|\[[^\]]*\]/gu, '')
    .replace(/\{[A-Za-z]\w*=([^{}]+)\}/gu, '$1')
    .replace(/\s*\n\s*/gu, '')
    .trim();
}

/* -- 时间 ------------------------------------------------------------------------- */

/** 秒，写成北京时间的哪一天。 */
export const dateAt = (seconds: number) => new Date(seconds * 1000 + 8 * 3600_000).toISOString().slice(0, 10);

export function longDate(date: string, zh: boolean): string {
  const [year, month, day] = date.split('-').map(Number);
  if (zh) return `${year} 年 ${month} 月 ${day} 日`;
  return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' });
}

/** 时间下拉框里的月份：新的在前。地址里写着、清单里没有的也放进去，不然下拉框选不中。 */
export function monthChoices(months: readonly Month[] = [], chosen: string): string[] {
  const all = new Set(months.filter(({ matches }) => matches > 0).map(({ month }) => month));
  if (chosen) all.add(chosen);
  return [...all].sort().reverse();
}

/* -- 每一格最上面的两行 ----------------------------------------------------------------- */

export const rateWord = (fight: boolean, zh: boolean) => (fight ? (zh ? '第一名的比例' : 'First-place rate') : zh ? '胜率' : 'Win rate');

const SORT_WORDS: Record<Exclude<Sort, 'picks'>, { zh: string; en: string; top: [string, string]; topEn: [string, string] }> = {
  winRate: { zh: '胜率', en: 'Win rate', top: ['胜率最高的是', '胜率最低的是'], topEn: ['Highest win rate:', 'Lowest win rate:'] },
  avgDamage: { zh: '平均伤害', en: 'Damage', top: ['平均伤害最高的是', '平均伤害最低的是'], topEn: ['Most damage:', 'Least damage:'] },
  avgMaxHit: { zh: '单次最高', en: 'Best hit', top: ['单次伤害最高的是', '单次伤害最低的是'], topEn: ['Biggest hit:', 'Smallest best hit:'] },
  avgKills: { zh: '平均击倒', en: 'Knockouts', top: ['击倒最多的是', '击倒最少的是'], topEn: ['Most knockouts:', 'Fewest knockouts:'] },
  avgTaken: { zh: '承受伤害', en: 'Damage taken', top: ['承受伤害最多的是', '承受伤害最少的是'], topEn: ['Most damage taken:', 'Least damage taken:'] },
  avgHealing: { zh: '治疗评分', en: 'Healing', top: ['治疗评分最高的是', '治疗评分最低的是'], topEn: ['Most healing:', 'Least healing:'] },
  avgDeaths: { zh: '平均被击倒', en: 'Downed', top: ['被击倒最多的是', '被击倒最少的是'], topEn: ['Downed most:', 'Downed least:'] },
  avgTransfer: { zh: '平均转账', en: 'Coins sent', top: ['转账最多的是', '转账最少的是'], topEn: ['Most coins sent:', 'Fewest coins sent:'] },
  avgGold: { zh: '结算星币', en: 'Coins at end', top: ['结算星币最多的是', '结算星币最少的是'], topEn: ['Most coins at end:', 'Fewest coins at end:'] },
  avgMovement: { zh: '移动步数', en: 'Steps', top: ['移动步数最多的是', '移动步数最少的是'], topEn: ['Most steps:', 'Fewest steps:'] },
  avgDiceSix: { zh: '投出 6 点', en: 'Sixes', top: ['投出 6 点最多的是', '投出 6 点最少的是'], topEn: ['Most sixes:', 'Fewest sixes:'] },
  avgTurns: { zh: '平均轮数', en: 'Rounds', top: ['打得最久的是', '结束得最快的是'], topEn: ['Longest matches:', 'Quickest matches:'] },
  avgAttack: { zh: '平均攻击力', en: 'Attack', top: ['攻击力最高的是', '攻击力最低的是'], topEn: ['Highest attack:', 'Lowest attack:'] },
  avgDefense: { zh: '平均防御力', en: 'Defense', top: ['防御力最高的是', '防御力最低的是'], topEn: ['Highest defense:', 'Lowest defense:'] },
  avgMaxHp: { zh: '生命值上限', en: 'Max health', top: ['生命值上限最高的是', '生命值上限最低的是'], topEn: ['Highest max health:', 'Lowest max health:'] },
  giveUpRate: { zh: '中途离开', en: 'Left early', top: ['中途离开最多的是', '中途离开最少的是'], topEn: ['Left early most:', 'Left early least:'] },
  careerFights: { zh: '生涯局数', en: 'Career matches', top: ['玩家的生涯里，', '玩家的生涯里，'], topEn: ['In players’ careers,', 'In players’ careers,'] },
};
export const sortName = (sort: Sort, fight: boolean, zh: boolean) => (sort === 'picks' ? (zh ? '出场' : 'Picks') : sort === 'winRate' ? rateWord(fight, zh) : SORT_WORDS[sort][zh ? 'zh' : 'en']);

const NOUNS: Record<Exclude<Sort, 'winRate'>, string> = {
  picks: 'picks',
  avgDamage: 'damage',
  avgMaxHit: 'best hit',
  avgKills: 'knockouts',
  avgTaken: 'damage taken',
  avgHealing: 'healing',
  avgDeaths: 'times downed',
  avgTransfer: 'coins sent',
  avgGold: 'coins at the end',
  avgMovement: 'steps',
  avgDiceSix: 'sixes rolled',
  avgTurns: 'rounds',
  avgAttack: 'attack',
  avgDefense: 'defense',
  avgMaxHp: 'max health',
  giveUpRate: 'leaving early',
  careerFights: 'career matches',
};
/** 英文里放进句子中间的叫法：“By times downed”。 */
export const sortNoun = (sort: Sort, fight: boolean) => (sort === 'winRate' ? rateWord(fight, false).toLowerCase() : NOUNS[sort]);

/** 某一项写成字。 */
export const told = (value: number, sort: Sort) => (sort === 'winRate' || sort === 'giveUpRate' ? pct(value) : isCount(sort) ? say(value) : mean(value));

/** 写在标题里的带上单位：光一个“8.57”看不出说的是什么。 */
function withUnit(value: number, sort: Sort, zh: boolean): string {
  const n = told(value, sort);
  if (sort === 'avgTurns') return zh ? `平均 ${n} 轮` : `${n} rounds`;
  if (sort === 'avgDeaths' || sort === 'avgKills' || sort === 'avgDiceSix') return zh ? `每局 ${n} 次` : `${n} per match`;
  if (sort === 'avgDamage' || sort === 'avgTaken') return zh ? `每局 ${n} 点` : `${n} per match`;
  if (sort === 'avgMaxHit') return zh ? `平均 ${n} 点` : `${n} on average`;
  if (sort === 'avgHealing') return zh ? `每局 ${n} 分` : `${n} per match`;
  if (sort === 'avgTransfer' || sort === 'avgGold') return zh ? `每局 ${n} 星币` : `${n} per match`;
  if (sort === 'avgMovement') return zh ? `每局 ${n} 步` : `${n} per match`;
  if (sort === 'avgAttack' || sort === 'avgDefense' || sort === 'avgMaxHp') return zh ? `平均 ${n} 点` : `${n} on average`;
  return n;
}

export type Lines = [string, string];

/** 角色这一格：按什么排，就说这一项谁最突出。都没有这一项、样本都太少、全都一样的，照实说，不点谁的名字。 */
export function heroesTitle(rows: readonly Placed[], matches: number, { sort, up, fight, slot }: { sort: Sort; up: boolean; fight: boolean; slot: Slot }, zh: boolean): Lines {
  if (!rows.length) return zh ? ['这些条件下，', '还没有收录对局。'] : ['No matches yet', 'with these filters.'];
  const [{ hero: top, few }] = rows;
  const name = shortName(top.name);
  if (sort === 'careerFights') return zh ? ['玩家的生涯里，', `${name}上场${up ? '最少' : '最多'}。`] : ['In players’ careers,', `${name} was played ${up ? 'least' : 'most'}.`];
  const what = sortName(sort, fight, zh);
  const value = valueOf(top, sort);
  if (value === null) return zh ? ['这些对局里，', `没有${what}的记录。`] : [`No record of ${sortNoun(sort, fight)}`, 'in these matches.'];
  if (few) return zh ? ['这些对局里，', `${what}的样本还太少。`] : ['Too few samples here', `to compare ${sortNoun(sort, fight)}.`];
  const n = told(value, sort);
  const solid = rows.filter((row) => !row.few);
  const last = valueOf(solid[solid.length - 1].hero, sort);
  if (solid.length > 1 && last !== null && told(last, sort) === n) return zh ? [`各角色的${what}`, `都是 ${n}${sort === 'picks' ? ' 次' : ''}。`] : [`${what}:`, `${n}, the same for everyone.`];
  if (sort === 'picks') {
    const head = slot === 'all' ? (zh ? `${say(matches)} 局里，` : `In ${matchesOf(matches)},`) : zh ? `${seatName(slot, true)}上，` : `In ${seatName(slot, false).toLowerCase()},`;
    return zh ? [head, `${name}出场${up ? '最少' : '最多'}。`] : [head, `${name} was picked ${up ? 'least' : 'most'}.`];
  }
  const words = SORT_WORDS[sort];
  const said = withUnit(value, sort, zh);
  const first = sort === 'winRate' && fight ? (zh ? ['最常拿第一名的是', '最少拿第一名的是'] : ['Finishes first most:', 'Finishes first least:']) : zh ? words.top : words.topEn;
  return zh ? [first[up ? 1 : 0], `${name}，${said}。`] : [first[up ? 1 : 0], `${name}, ${said}.`];
}

/** 英文里“1 is”“82 are”。 */
const isAre = (n: number) => `${say(n)} ${n === 1 ? 'is' : 'are'}`;

const inEvery = (rate: number, zh: boolean) => {
  const { of, n } = often(rate);
  return { head: zh ? `每 ${say(of)} 局里，` : `In every ${say(of)} matches,`, n };
};

export function heroTitle(hero: Hero, zh: boolean): Lines {
  const name = shortName(hero.name);
  if (!hero.picks) return zh ? ['这些条件下，', `${name}没有出场。`] : ['With these filters,', `${name} was not picked.`];
  const { head, n } = inEvery(hero.matchPresenceRate, zh);
  return zh ? [head, `有 ${say(n)} 局见得到${name}。`] : [head, `${name} shows up in ${say(n)}.`];
}

/** 比平均高多少。 */
export function versus(rate: number | null, average: number, zh: boolean): string {
  if (rate === null) return '';
  const gap = Math.round((rate - average) * 10) / 10;
  if (!gap) return zh ? '和平均一样' : 'the same as average';
  return zh ? `比平均${gap > 0 ? '高' : '低'} ${Math.abs(gap)} 个百分点` : `${Math.abs(gap)} ${Math.abs(gap) === 1 ? 'point' : 'points'} ${gap > 0 ? 'above' : 'below'} average`;
}

/** 没有记录难度的有几局。 */
export const lostOf = (summary?: readonly LevelRow[]) => summary?.find(({ key }) => key === 'unknown')?.matches ?? 0;

/** lost 是没有记录难度的有几局：很早的月份几乎全是这样，和本来就不分难度的不是一回事。 */
export function levelsTitle(rows: readonly LevelRow[], matches: number, lost: number, zh: boolean): Lines {
  if (!matches) return zh ? ['这些条件下，', '还没有收录对局。'] : ['No matches yet', 'with these filters.'];
  if (!rows.length && lost * 2 > matches) return zh ? ['这些对局，', '没有记录难度。'] : ['These matches', 'have no difficulty recorded.'];
  if (!rows.length) return zh ? ['这些对局，', '不分难度。'] : ['These matches', 'have no difficulty.'];
  const top = rows.reduce((a, b) => (b.matches > a.matches ? b : a));
  if (top.matches === matches) return zh ? ['这些对局，', `打的都是${levelName(top.key, zh)}。`] : ['These matches', `are all on ${levelName(top.key, zh)}.`];
  const { head, n } = inEvery((top.matches * 100) / matches, zh);
  return zh ? [head, `有 ${say(n)} 局打的是${levelName(top.key, zh)}。`] : [head, `${isAre(n)} on ${levelName(top.key, zh)}.`];
}

/** 有的对局不知道是在哪张地图上打的，只在知道的里面算。all 是一共有几局。 */
export function mapsTitle(maps: readonly GameMap[], all: number, zh: boolean): Lines {
  const top = maps.length ? maps.reduce((a, b) => (b.matchCount > a.matchCount ? b : a)) : null;
  const matches = maps.reduce((sum, map) => sum + map.matchCount, 0);
  if (!all) return zh ? ['这段时间里，', '还没有收录对局。'] : ['No matches yet', 'in this period.'];
  if (!top || !matches) return zh ? ['这些对局，', '没有记录在哪张地图。'] : ['These matches', 'have no map recorded.'];
  if (top.matchCount === matches) return zh ? ['这些对局，', `都在${mapName(top.name)}。`] : ['These matches', `are all on ${mapName(top.name)}.`];
  const { head, n } = inEvery((top.matchCount * 100) / matches, zh);
  return zh ? [head, `有 ${say(n)} 局在${mapName(top.name)}。`] : [head, `${isAre(n)} on ${mapName(top.name)}.`];
}

export function seatsTitle(slot: number, first: Hero | undefined, zh: boolean): Lines {
  if (!first) return zh ? ['这些条件下，', '还没有收录对局。'] : ['No matches yet', 'with these filters.'];
  return zh ? [`${slot + 1} 号位上，`, `${shortName(first.name)}坐得最多。`] : [`In seat ${slot + 1},`, `${shortName(first.name)} is the most common.`];
}

export function pairsTitle(first: Pair | undefined, rate: boolean, zh: boolean): Lines {
  if (!first) return zh ? ['这些条件下，', '还没有够多的组合。'] : ['Not enough pairs yet', 'with these filters.'];
  const [a, b] = [shortName(first.nameA), shortName(first.nameB)];
  if (rate) return zh ? [`${a}和${b}，`, `一起打，胜率 ${pct(first.winRate)}。`] : [`${a} and ${b}`, `win ${pct(first.winRate)} together.`];
  return zh ? [`${a}和${b}，`, `一起打了 ${say(first.matches)} 局。`] : [`${a} and ${b}`, `shared ${matchesOf(first.matches)}.`];
}

/** 这一份是什么时候算好的，照看的人那边的时间写。 */
export function madeAt(iso: string, zh: boolean): string {
  const at = new Date(iso);
  if (Number.isNaN(at.getTime())) return '';
  const clock = `${at.getHours()}:${String(at.getMinutes()).padStart(2, '0')}`;
  return zh ? `${at.getMonth() + 1} 月 ${at.getDate()} 日 ${clock}` : `${at.toLocaleDateString('en-US', { month: 'short', day: 'numeric' })}, ${clock}`;
}

/* -- 右边说的话 --------------------------------------------------------------------- */

/** 胜率和平均比：“胜率 95.9%，比平均高 0.6 个百分点”。few 是样本太少：不比，写明仅供参考。 */
function rateSaid(rate: number | null, average: number, fight: boolean, zh: boolean, few = false): string {
  if (rate === null) return '';
  const gap = few ? (zh ? '局数太少，仅供参考' : 'from very few matches') : versus(rate, average, zh);
  if (zh) return `${rateWord(fight, true)} ${pct(rate)}，${gap}。`;
  return `${fight ? `Finished first ${pct(rate)} of the time` : `Win rate ${pct(rate)}`}, ${gap}.`;
}

/** 选了号位的，“每 100 局里有几局见得到”说的是另一回事，不写。 */
export function heroSaid(hero: Hero, { average, fight, slot }: { average: number; fight: boolean; slot: Slot }, zh: boolean): string {
  if (!hero.picks) return zh ? '这些条件下没有出场。' : 'Not picked with these filters.';
  const seen = slot === 'all' ? oftenSaid(hero.matchPresenceRate, zh) : '';
  const picks = zh ? `出场 ${say(hero.picks)} 次${seen && `，${seen}见得到`}。` : `Picked ${counted(hero.picks, 'time')}${seen && `, in ${seen}`}. `;
  return (picks + rateSaid(hero.winRate, average, fight, zh, hero.picks < FEW_MATCHES)).trim();
}

/** 生涯里的数字，不受条件影响。没有突破这回事的角色，接口给的是 0。 */
export function careerSaid({ career: { fightCount, ownedRate, breakthroughRate } }: Hero, zh: boolean): string {
  const done = breakthroughRate > 0 ? (zh ? `，其中 ${pct(breakthroughRate)} 完成了最终突破` : `, and ${pct(breakthroughRate)} of those finished the last breakthrough`) : '';
  return zh
    ? `玩家的生涯里，一共上场 ${say(fightCount)} 局。同步过游戏数据的账号里，${pct(ownedRate)} 拥有这个角色${done}。`
    : `Played in ${matchesOf(fightCount)} across players’ careers. ${pct(ownedRate)} of synced accounts own this character${done}.`;
}

/** 全部都是：“这 80 局都”。 */
const everyOne = (matches: number, zh: boolean) => (zh ? `这 ${say(matches)} 局都` : matches === 1 ? 'The only match' : `All ${say(matches)} matches`);

export function levelSaid(row: LevelRow, matches: number, zh: boolean): string {
  if (!row.matches) {
    if (zh) return `${row.key === 'extreme' ? '极限难度限时开启，' : ''}这些条件下尚未收录对局。`;
    return `${row.key === 'extreme' ? 'Extreme is only open for a limited time. ' : ''}No matches yet with these filters.`;
  }
  const share = row.matches === matches ? `${everyOne(matches, zh)}${zh ? '是' : ''}` : oftenSaid((row.matches * 100) / matches, zh);
  const parts = [
    row.winRate !== null && (zh ? `胜率 ${pct(row.winRate)}` : `Win rate ${pct(row.winRate)}`),
    row.avgTurns !== null && (zh ? `平均打 ${mean(row.avgTurns)} 轮` : `${mean(row.avgTurns)} rounds on average`),
    row.giveUpRate !== null && (zh ? `${pct(row.giveUpRate)} 的人中途离开` : `${pct(row.giveUpRate)} of players left early`),
  ].filter(Boolean);
  return zh ? `${share}。${parts.join('，')}${parts.length ? '。' : ''}` : `${share}. ${parts.join(', ')}${parts.length ? '.' : ''}`.trim();
}

/** 玩家对战的地图。四个人里总有一个第一名，比例总在四分之一上下，不写。 */
export const isFightMap = ({ coopMatchCount = 0, pvpMatchCount = 0 }: Pick<GameMap, 'coopMatchCount' | 'pvpMatchCount'>) => pvpMatchCount > coopMatchCount;

/** all 是知道地图的一共有几局。 */
export function mapSaid(map: GameMap, all: number, zh: boolean): string {
  const rate = all ? (map.matchCount * 100) / all : 0;
  const share = all && map.matchCount === all ? everyOne(all, zh) : oftenSaid(rate, zh);
  const verb = (map.matchCount === all ? all : often(rate).n) === 1 ? 'is' : 'are';
  const parts = [
    map.winRate !== null && !isFightMap(map) && (zh ? `胜率 ${pct(map.winRate)}` : `Win rate ${pct(map.winRate)}`),
    map.avgTurns != null && (zh ? `平均打 ${mean(map.avgTurns)} 轮` : `${mean(map.avgTurns)} rounds on average`),
  ].filter(Boolean);
  if (!parts.length) return zh ? `${share}在这里打。` : `${share} ${verb} played here.`;
  return zh ? `${share}在这里打。${parts.join('，')}。` : `${share} ${verb} played here. ${parts.join(', ')}.`;
}

/** 四个位子差不到两个点的，直接说几乎一样。 */
export function seatSaid(slot: number, totals: Overview['slotTotals'], fight: boolean, zh: boolean): string {
  const rates = totals.flatMap(({ winRate }) => (winRate === null ? [] : [winRate]));
  const mine = totals.find((seat) => seat.slot === slot)?.winRate;
  if (mine === null || mine === undefined) return '';
  const [low, high] = [Math.min(...rates), Math.max(...rates)];
  if (rates.length === 4 && pct(low) === pct(high)) return zh ? `四个位子的${rateWord(fight, true)}都是 ${pct(mine)}。` : `Players in every seat ${fight ? 'finish first' : 'win'} ${pct(mine)} of the time.`;
  const near = high - low <= 2;
  if (zh) return `坐这个位子的人，${rateWord(fight, true)}是 ${pct(mine)}。四个位子${near ? '几乎一样，都在' : '从'} ${pct(low)} 到 ${pct(high)}${near ? ' 之间' : ''}。`;
  return `Players in this seat ${fight ? 'finish first' : 'win'} ${pct(mine)} of the time. ${near ? 'All four seats are close,' : 'The four seats range'} from ${pct(low)} to ${pct(high)}.`;
}

/** 玩家对战里只有一个人能赢，两个人一起的胜率没有意义。 */
export function pairSaid(pair: Pair, { average, fight }: { average: number; fight: boolean }, zh: boolean): string {
  const share = oftenSaid(pair.pickRate, zh);
  const played = zh ? `一起打了 ${say(pair.matches)} 局，${share}。` : `Played ${matchesOf(pair.matches)} together, ${share}. `;
  return (played + (fight ? '' : rateSaid(pair.winRate, average, false, zh, pair.matches < FEW_MATCHES))).trim();
}

/* -- 页尾：这些数字怎么算 ---------------------------------------------------------------- */

/** 每一格说自己用得上的几句。hero 是只看着的那个角色。 */
export function notesOf(tab: 'heroes' | 'hero' | 'extreme' | 'overview' | 'maps' | 'slots' | 'synergy', { overview, maps, synergies }: Pick<Stats, 'overview' | 'maps' | 'synergies'>, wire: Pick<Wire, 'month' | 'mode' | 'arenaId' | 'mutator'>, zh: boolean, hero?: Hero): string[] {
  const { uniqueMatches, earliestMatchAt, latestMatchAt, deepSampleMatches, liveRoomsCount, chipSamplePlayers, recommendedMinMatches, difficultySummary, mutatorSampleMatches } = overview;
  if (!uniqueMatches) return [];
  const fight = isFight(wire, overview);
  const floor = say(recommendedMinMatches);
  const replays = zh ? `只在有完整回放的 ${say(deepSampleMatches)} 局里算` : `the ${matchesOf(deepSampleMatches)} with a full replay`;
  const rooms = zh ? `只在看到过的 ${say(liveRoomsCount)} 个正在进行的房间里算` : `${counted(liveRoomsCount, 'room')} seen while in play`;
  const notes = [zh ? `一共 ${say(uniqueMatches)} 局。同一局只算一次，不算电脑玩家。` : `${matchesOf(uniqueMatches)} in total. Each match counts once; bots do not count.`];
  if ((tab === 'heroes' || tab === 'hero' || tab === 'slots' || tab === 'synergy') && wire.mode === 'all' && overview.modeBreakdown.coop > 0 && (overview.modeBreakdown.pvp > 0 || overview.modeBreakdown.other > 0)) {
    notes.push(zh
      ? '当前为全部模式，包含合作局、玩家对战和其他模式（各模式胜率口径不同）；查看纯合作胜率请切换到“合作局”。'
      : 'All modes mixes co-op, player vs player, and other modes (which define winning differently). Switch to Co-op for pure co-op win rates.');
  }
  if (wire.arenaId) notes.push(zh ? '选了地图时，没有记录地图的对局不算在内。' : 'With a map selected, matches with no map recorded are left out.');
  if (wire.mutator) notes.push(zh ? '选了地图畸变时，只统计已解析到该词条的对局。' : 'With a map mutator selected, only matches where that mutator was recorded are counted.');
  if (tab === 'extreme') {
    if (mutatorSampleMatches && mutatorSampleMatches > 0) {
      notes.push(zh ? `地图畸变数据取自已提取词条的 ${say(mutatorSampleMatches)} 局；每局极限魔法学院固定包含 1 条核心畸变与 3–4 条通用/学院畸变。` : `Map mutator stats come from ${matchesOf(mutatorSampleMatches)} with extracted mutator tags; each Extreme Magic Academy match rolls 1 core mutator plus 3–4 modifier mutators.`);
    }
    if (deepSampleMatches) notes.push(zh ? `平均轮数、伤害、治疗、击倒与被击倒，${replays}。` : `Average rounds, damage, healing, knockouts and times downed come from ${replays}.`);
    if (chipSamplePlayers) notes.push(zh ? `筹码选择率在记录到筹码的 ${say(chipSamplePlayers)} 人次里算。` : `Chip pick rates are out of ${say(chipSamplePlayers)} players with recorded chips.`);
  }
  if (earliestMatchAt && latestMatchAt) {
    const [from, to] = [dateAt(earliestMatchAt), dateAt(latestMatchAt)].map((date) => longDate(date, zh));
    notes.push(zh ? `最早的一局是 ${from}，最近的一局是 ${to}。${wire.month ? '一个月从北京时间 1 日 0 点算到月底。' : ''}` : `The earliest is from ${from}, the latest from ${to}.${wire.month ? ' Months follow Beijing time.' : ''}`);
  }
  if (tab === 'heroes' || tab === 'hero') {
    if (!deepSampleMatches) notes.push(zh ? '这些对局都没有完整的回放，所以没有伤害、轮数、转账、步数和被击倒等对局细节数字。' : 'None of these matches has a full replay, so damage, rounds, coins sent, steps and times downed are missing.');
    else if (tab === 'heroes') notes.push(zh ? `伤害、单次最高、击倒、承伤、治疗、被击倒、转账、步数、投出 6 点和轮数，${replays}。` : `Damage, best hit, knockouts, damage taken, healing, times downed, coins sent, steps, sixes and rounds come from ${replays}.`);
    else {
      const n = hero?.deepSamples;
      notes.push(zh
        ? `除了结算时的星币、攻击力、防御力和生命值上限，上面的平均数${replays}${n === undefined ? '' : `，这个角色在里面出场 ${say(n)} 次`}。`
        : `Except for coins at the end, attack, defense and max health, the averages come from ${replays}${n === undefined ? '' : `, where this character was picked ${counted(n, 'time')}`}.`);
    }
    if (liveRoomsCount && tab === 'heroes') notes.push(zh ? `攻击力、防御力和生命值上限，${rooms}。` : `Attack, defense and max health come from ${rooms}.`);
    else if (liveRoomsCount) {
      const n = hero?.liveSamples;
      notes.push(zh
        ? `攻击力、防御力和生命值上限，${rooms}${n === undefined ? '' : `，见过这个角色 ${say(n)} 次`}。`
        : `Attack, defense and max health come from ${rooms}${n === undefined ? '' : `, where this character was seen ${counted(n, 'time')}`}.`);
    }
  }
  if (tab === 'heroes') {
    notes.push(zh ? `出场不到 ${floor} 次的角色，${rateWord(fight, true)}写成灰色，仅供参考。` : `${rateWord(fight, false)}s in gray come from fewer than ${floor} picks, so treat them as a rough guide.`);
  }
  if (tab === 'heroes' || tab === 'hero') {
    notes.push(zh ? '生涯局数是收录到的玩家生涯里的总数，不受上面的条件影响。' : 'Career matches are totals from players’ careers; the filters above do not change them.');
  }
  if (tab === 'overview' && levelRows(difficultySummary).length) {
    notes.push(deepSampleMatches
      ? zh ? `平均轮数和平均伤害，${replays}。` : `Average rounds and damage come from ${replays}.`
      : zh ? '这些对局都没有完整的回放，所以没有平均轮数和平均伤害。' : 'None of these matches has a full replay, so average rounds and damage are missing.');
    notes.push(zh ? '中途离开按人次算。' : 'Leaving early is counted per player.');
  }
  if (tab === 'maps') {
    const lost = uniqueMatches - maps.reduce((sum, map) => sum + map.matchCount, 0);
    if (lost > 0) notes.push(zh ? `有 ${say(lost)} 局不知道是在哪张地图上打的，没有列出来。` : `Not listed: ${matchesOf(lost)} with no map recorded.`);
    if (liveRoomsCount) notes.push(zh ? `另外还看到过 ${say(liveRoomsCount)} 个正在进行的房间，没有算进局数。` : `Not counted: ${counted(liveRoomsCount, 'room')} seen while still in play.`);
  }
  if (tab === 'slots') notes.push(zh ? '一个角色坐四个位子的比例，加起来是 100%。' : 'A character’s four seat shares add up to 100%.');
  if (tab === 'synergy') {
    if (synergies.length < MOST_PAIRS) notes.push(zh ? '一起打得太少的组合没有列出来。' : 'Pairs with too few matches together are not listed.');
    else if (fight) notes.push(zh ? `只列出一起打得最多的 ${MOST_PAIRS} 对。` : `Only the ${MOST_PAIRS} pairs with the most matches together are listed.`);
    else notes.push(zh ? `按局数排时，列出一起打得最多的 ${MOST_PAIRS} 对；按胜率排时，列出胜率最高的 ${MOST_PAIRS} 对，局数太少的不算。` : `Sorted by matches, the ${MOST_PAIRS} pairs that played together most are listed; sorted by win rate, the ${MOST_PAIRS} highest, leaving out pairs with too few matches.`);
    if (chipSamplePlayers) notes.push(zh ? `筹码的比例，在记录到筹码的 ${say(chipSamplePlayers)} 人次里算。` : `Chip rates are out of ${say(chipSamplePlayers)} players whose chips were recorded.`);
  }
  return notes;
}
