/**
 * 数据统计的条件全部写在地址里，以地址为准：前进后退、刷新、发给别人，看到的都是同一个样子。
 * 参数的名字和旧页面一样（启动器、导出的图、别人存着的链接都在用），新加的只有 hero、sort、asc。
 */

/** 五格各看什么。meta 是更早的叫法，等于 maps。 */
export const TABS = ['heroes', 'overview', 'maps', 'slots', 'synergy'] as const;
export type Tab = (typeof TABS)[number];

export const LEVELS = ['extreme', 'crazy', 'nightmare', 'hard', 'normal', 'unknown'] as const;
export type Level = (typeof LEVELS)[number];

export type Mode = 'coop' | 'pvp' | 'other' | 'all';
export const DEFAULT_MODE: Mode = 'coop';

/** 0 是 1 号位。front 是 1、2 号位，back 是 3、4 号位。 */
export const SLOTS = ['all', 'front', 'back', '0', '1', '2', '3'] as const;
export type Slot = (typeof SLOTS)[number];

export const SORTS = [
  'picks',
  'winRate',
  'avgDamage',
  'avgMaxHit',
  'avgKills',
  'avgTaken',
  'avgHealing',
  'avgDeaths',
  'avgTransfer',
  'avgGold',
  'avgMovement',
  'avgDiceSix',
  'avgTurns',
  'avgAttack',
  'avgDefense',
  'avgMaxHp',
  'giveUpRate',
  'careerFights',
] as const;
export type Sort = (typeof SORTS)[number];

/** 越小越好的几项，头一次点从小到大排。 */
const SMALL_FIRST: ReadonlySet<Sort> = new Set(['avgTurns', 'avgDeaths', 'giveUpRate']);
export const startsUp = (sort: Sort) => SMALL_FIRST.has(sort);

/** 地图那一格按什么排：局数，或者某种难度的胜率。写在同一个 sort 里。 */
export const MAP_SORTS = ['picks', 'extreme', 'crazy', 'nightmare', 'hard', 'normal'] as const;
export type MapSort = (typeof MAP_SORTS)[number];

export interface View {
  tab: Tab;
  /** 只看一个角色的那一页，没有是 0。 */
  hero: number;
  mode: Mode;
  level: Level | 'all';
  /** 地图编号，全部是 0。 */
  map: number;
  /** YYYY-MM，没有选是空的。选了月份就不看 days。 */
  month: string;
  /** 近几天，全部时间是 0。 */
  days: number;
  slot: Slot;
  sort: Sort;
  /** 地图那一格的排法，别的格用 sort。 */
  rank: MapSort;
  /** 从小到大。 */
  up: boolean;
}

/** 没有写从哪头排起时：胜率从低到高，最难的地图在最前。 */
const upOf = ({ tab, sort, rank }: Pick<View, 'tab' | 'sort' | 'rank'>) => (tab === 'maps' ? rank !== 'picks' : startsUp(sort));

type Search = Pick<URLSearchParams, 'get'>;

const oneOf = <T extends string>(list: readonly T[], raw: string | null, otherwise: T): T => {
  const word = (raw ?? '').trim().toLowerCase();
  return list.find((item) => item.toLowerCase() === word) ?? otherwise;
};

const whole = (raw: string | null): number => (/^\d{1,9}$/u.test(raw ?? '') ? Number(raw) : 0);

/** 东八区现在是哪个月。服务器按北京时间分月。 */
export function monthNow(at: Date = new Date()): string {
  return new Date(at.getTime() + 8 * 3600_000).toISOString().slice(0, 7);
}

export function readView(params: Search, thisMonth: string = monthNow()): View {
  const named = (params.get('tab') ?? '').trim().toLowerCase();
  const tab = named === 'meta' ? 'maps' : oneOf(TABS, named, 'heroes');
  const level = oneOf(['all', ...LEVELS], params.get('difficulty'), 'all');
  const word = (params.get('month') ?? '').trim().toLowerCase();
  const month = word === 'current' || word === 'this' ? thisMonth : /^\d{4}-(?:0[1-9]|1[0-2])$/u.test(word) ? word : '';
  const days = whole(params.get('days'));
  const map = whole(params.get('map'));
  const rawMode = params.get('mode');
  // 只有合作局分难度：写了难度就是合作局；旧链接只带地图号不带模式时保留全部模式，其余默认看合作局。
  const mode: Mode = level !== 'all'
    ? 'coop'
    : rawMode !== null
      ? oneOf<Mode>(['coop', 'pvp', 'other', 'all'], rawMode, DEFAULT_MODE)
      : map > 0 ? 'all' : DEFAULT_MODE;
  const maps = tab === 'maps';
  const sort = oneOf(SORTS, maps ? null : params.get('sort'), 'picks');
  const rank = oneOf(MAP_SORTS, maps ? params.get('sort') : null, 'picks');
  const order = params.get('asc');
  return {
    tab,
    hero: tab === 'heroes' ? whole(params.get('hero')) : 0,
    mode,
    level,
    map,
    month,
    days: !month && [7, 30, 90].includes(days) ? days : 0,
    slot: oneOf(SLOTS, params.get('slot'), 'all'),
    sort,
    rank,
    up: order === null ? upOf({ tab, sort, rank }) : order === '1',
  };
}

/** 哪几个条件对这一格有用。没有用的不放出来，也不发给服务器。 */
export type Filter = 'mode' | 'level' | 'map' | 'time' | 'slot';
export function filtersOf({ tab, hero }: Pick<View, 'tab' | 'hero'>): readonly Filter[] {
  if (tab === 'overview') return ['map', 'time'];
  if (tab === 'maps') return ['time'];
  if (tab === 'heroes' && !hero) return ['mode', 'level', 'map', 'time', 'slot'];
  return ['mode', 'level', 'map', 'time'];
}

/** 这一格不放出来的条件，还原成默认值。从一行、一格点进别处时用：看不见的条件跟着走，数字就和刚才点的对不上了。 */
export function unseen(view: Pick<View, 'tab' | 'hero'>): Partial<View> {
  const use = filtersOf(view);
  const change: Partial<View> = {};
  if (!use.includes('mode')) change.mode = DEFAULT_MODE;
  if (!use.includes('level')) change.level = 'all';
  if (!use.includes('map')) change.map = 0;
  return change;
}

const EVERY: View = { tab: 'heroes', hero: 0, mode: DEFAULT_MODE, level: 'all', map: 0, month: '', days: 0, slot: 'all', sort: 'picks', rank: 'picks', up: false };

/**
 * 换一个条件、换一格以后的地址（问号后面那一段，开头带问号；什么都没有时是空的）。
 * now 是现在的地址：不认识的参数留着。只在原来那一格有用的（号位、排序、哪个角色），换格时去掉。
 */
export function toView(now: URLSearchParams, change: Partial<View>, thisMonth?: string): string {
  const old = readView(now, thisMonth);
  const moved = change.tab !== undefined && change.tab !== old.tab;
  const next: View = { ...old, ...(moved && { hero: 0, slot: EVERY.slot, sort: EVERY.sort, rank: EVERY.rank, up: EVERY.up }), ...change };
  // 只有合作局分难度：选了难度就切回合作局；反过来，切到非合作局或全部模式时清掉难度。
  if (change.level !== undefined && next.level !== 'all') next.mode = 'coop';
  else if (change.mode !== undefined && next.mode !== 'coop') next.level = 'all';
  else if (next.mode !== 'coop') next.level = 'all';
  if (change.month) next.days = 0;
  else if (change.days) next.month = '';
  if ((change.sort ?? change.rank) !== undefined && change.up === undefined) next.up = upOf(next);
  const params = new URLSearchParams(now);
  const put = (name: string, value: string | number, empty: string | number) => (value === empty ? params.delete(name) : params.set(name, String(value)));
  const modeDefault: Mode = next.level === 'all' && next.map > 0 ? 'all' : DEFAULT_MODE;
  put('tab', next.tab, 'heroes');
  put('hero', next.tab === 'heroes' ? next.hero : 0, 0);
  put('mode', next.mode, modeDefault);
  put('difficulty', next.level, 'all');
  put('map', next.map, 0);
  put('month', next.month, '');
  put('days', next.month ? 0 : next.days, 0);
  put('slot', next.slot, 'all');
  put('sort', next.tab === 'maps' ? next.rank : next.sort, 'picks');
  if (next.up === upOf(next)) params.delete('asc');
  else params.set('asc', next.up ? '1' : '0');
  const text = params.toString();
  return text ? `?${text}` : '';
}

/** 问服务器要的是哪一份，用接口的叫法。读回来的数字说的就是这些条件下的对局。 */
export interface Wire {
  slot: Slot;
  mode: Mode;
  difficulty: Level | 'all';
  days: number;
  arenaId: number;
  month: string;
}

/** 这一格用不上的条件不带，五格平常共用一份，换格不用再等。 */
export function wireOf(view: View): Wire {
  const use = new Set(filtersOf(view));
  return {
    slot: use.has('slot') ? view.slot : 'all',
    mode: use.has('mode') ? view.mode : 'all',
    difficulty: use.has('level') ? view.level : 'all',
    days: view.days,
    arenaId: use.has('map') ? view.map : 0,
    month: view.month,
  };
}
