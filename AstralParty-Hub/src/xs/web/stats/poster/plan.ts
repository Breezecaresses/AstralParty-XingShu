/** 全部角色的排行图上写哪些字、画哪几列。只有计算，好写测试；怎么画在 paint.ts。 */

import { mutatorName } from '../../figures/mutators.ts';
import { averageOf, cutSaid, dateAt, heroesTitle, isCount, isFight, levelName, longDate, madeAt, mapName, monthName, notesOf, pct, scaleOf, say, seatName, shortName, sortName, sortNoun, told, valueOf, type Lines, type Placed, type Scale } from '../facts.ts';
import { type Sort, type Wire } from '../address.ts';
import type { Hero, Stats } from '../types.ts';

/** 排行图固定展示的九列；若当前按其他扩展指标排序，会把该列插入到胜率后方便对照。 */
const POSTER_SORTS: readonly Sort[] = ['picks', 'winRate', 'avgDamage', 'avgTransfer', 'avgAttack', 'avgTurns', 'avgDeaths', 'giveUpRate', 'careerFights'];

export interface Row {
  id: number;
  name: string;
  /** 玩家的叫法，和名字一样的不写。 */
  called: string;
  /** 正在排的那一项样本太少，画成空心。 */
  few: boolean;
  /** 出场太少，胜率写成灰色。 */
  rough: boolean;
  /** 正在排的那一项。 */
  value: number | null;
  /** 每一列一个。 */
  cells: string[];
}

export interface Poster {
  lines: Lines;
  /** 说的是哪些对局，数到哪天，怎么排的。 */
  where: string;
  /** 前面的小方格是一格一格数次数，还是在一条线的什么位置。 */
  counts: boolean;
  scale: Scale;
  /** 小方格上面写的：一格是多少。 */
  key: string;
  /** 刻度线上面写的：两头，和平均。没有的是空的。 */
  ends: [string, string];
  middle: string;
  /** rough：出场太少的，这一列写成灰色。 */
  columns: { name: string; on: boolean; rough: boolean }[];
  up: boolean;
  average: { name: string; cells: string[] };
  rows: Row[];
  /** 从第几行起是样本太少的，没有是 -1。 */
  cut: number;
  cutSaid: string;
  /** 一次都没有出场的，写在最下面。 */
  absent: string;
  notesTitle: string;
  notes: string[];
  made: string;
  file: string;
}

/** 一行最多画几格。 */
const MOST = 24;

/** 看的是哪些对局：只写收窄了的条件。 */
function whereOf({ mode, difficulty, arenaId, month, days, slot, mutator }: Wire, maps: Stats['maps'], zh: boolean): string[] {
  const map = arenaId ? maps.find((one) => one.arenaId === arenaId)?.name : '';
  return [
    difficulty !== 'all' ? (zh && difficulty !== 'unknown' ? `${levelName(difficulty, true)}难度` : levelName(difficulty, zh))
      : mode === 'coop' ? (zh ? '合作局' : 'Co-op')
      : mode === 'pvp' ? (zh ? '玩家对战' : 'Player vs player')
      : mode === 'other' ? (zh ? '其他模式' : 'Other modes') : '',
    arenaId ? (map ? mapName(map) : zh ? `编号 ${arenaId} 的地图` : `Map ${arenaId}`) : '',
    mutator ? (zh ? `畸变·${mutatorName(mutator, true)}` : `Mutator: ${mutatorName(mutator, false)}`) : '',
    month ? monthName(month, zh) : days ? (zh ? `近 ${days} 天` : `Last ${days} days`) : '',
    slot !== 'all' ? seatName(slot, zh) : '',
  ].filter((bit) => bit !== '');
}

/** stats 说的必须就是 wire 这些条件下的对局；rows 是照 sort 排好的，没有出场的不在里面。 */
export function posterOf({ stats, wire, sort, up, rows, zh }: { stats: Stats; wire: Wire; sort: Sort; up: boolean; rows: readonly Placed[]; zh: boolean }): Poster {
  const { overview, heroes, maps, mapDifficultyMatrix, generatedAt } = stats;
  const fight = isFight(wire, overview);
  const counts = isCount(sort);
  const scale = scaleOf(rows, sort, overview, MOST);
  const where = whereOf(wire, mapDifficultyMatrix ?? maps, zh);
  const until = overview.latestMatchAt ? longDate(dateAt(overview.latestMatchAt), zh) : '';
  const name = zh ? sortName(sort, fight, true) : sortNoun(sort, fight);
  const order = zh
    ? `按${name}从${counts ? (up ? '少到多' : '多到少') : up ? '低到高' : '高到低'}排`
    : `Sorted by ${name}, ${counts ? (up ? 'fewest' : 'most') : up ? 'lowest' : 'highest'} first`;
  const scope = where.length ? where.join(zh ? '，' : ', ') : zh ? '全部对局' : 'All matches';
  const shownSorts: Sort[] = POSTER_SORTS.includes(sort) ? [...POSTER_SORTS] : [POSTER_SORTS[0], POSTER_SORTS[1], sort, ...POSTER_SORTS.slice(2)];
  const heads: (Poster['columns'][number] & { cell: (hero: Hero) => string; average: string })[] = shownSorts.map((one) => {
    const mean = averageOf(overview, one);
    return {
      name: one === 'winRate' && fight ? (zh ? '第一名' : 'First') : sortName(one, fight, zh),
      on: one === sort,
      rough: one === 'winRate',
      cell: (hero) => {
        const value = valueOf(hero, one);
        return value === null ? '—' : told(value, one);
      },
      average: mean === null ? '' : told(mean, one),
    };
  });
  // 出场的后面写出场率。
  heads.splice(1, 0, { name: zh ? '出场率' : 'Seen in', on: false, rough: false, cell: (hero) => pct(hero.matchPresenceRate), average: '' });
  const missing = heroes.filter(({ heroId }) => !rows.some(({ hero }) => hero.heroId === heroId)).map((hero) => shortName(hero.name));
  const seen = zh
    ? `出场率是 100 局里有几局${wire.slot === 'all' ? '见得到这个角色' : '是这个角色坐在这里'}。`
    : wire.slot === 'all' ? 'Seen in: out of 100 matches, how many had this character.' : 'Seen in: out of 100 matches, how many had this character in this seat.';
  const [first, ...rest] = notesOf('heroes', stats, wire, zh);
  // 和页面上别的日子一样，照北京时间写是哪一天。
  const made = Date.parse(generatedAt) / 1000;
  const stamp = Number.isNaN(made) ? '' : dateAt(made).replace(/\D/gu, '');
  return {
    lines: heroesTitle(rows, overview.uniqueMatches, { sort, up, fight, slot: wire.slot }, zh),
    where: zh ? `${scope}${until && `，数到 ${until}`}。${order}。` : `${scope}${until && `, up to ${until}`}. ${order}.`,
    counts,
    scale,
    key: sort === 'careerFights' ? (zh ? `一格是 ${say(scale.unit)} 局` : `One square is ${say(scale.unit)} ${scale.unit === 1 ? 'match' : 'matches'}`) : zh ? `一格是 ${say(scale.unit)} 次出场` : `One square is ${say(scale.unit)} ${scale.unit === 1 ? 'pick' : 'picks'}`,
    ends: scale.empty ? ['', ''] : [told(scale.line[0], sort), told(scale.line[1], sort)],
    middle: scale.average === null ? '' : `${zh ? '平均' : 'Average'} ${told(scale.average, sort)}`,
    columns: heads.map(({ name: head, on, rough }) => ({ name: head, on, rough })),
    up,
    average: { name: zh ? '全部角色平均' : 'All characters', cells: heads.map(({ average }) => average) },
    rows: rows.map(({ hero, few, rough }) => ({
      id: hero.heroId,
      name: shortName(hero.name),
      called: hero.slang && !hero.name.includes(hero.slang) ? hero.slang : '',
      few,
      rough,
      value: valueOf(hero, sort),
      cells: heads.map(({ cell }) => cell(hero)),
    })),
    cut: scale.empty ? -1 : rows.findIndex(({ few }) => few),
    cutSaid: cutSaid(sort, overview.recommendedMinMatches, zh),
    absent: missing.length ? `${zh ? '这些条件下没有出场：' : 'Not picked: '}${missing.join(zh ? '、' : ', ')}${zh ? '。' : '.'}` : '',
    notesTitle: zh ? '这些数字怎么算' : 'How these numbers work',
    notes: [first, seen, ...rest].filter(Boolean),
    made: stamp && (zh ? `${madeAt(generatedAt, true)} 的数据` : `Data from ${madeAt(generatedAt, false)}`),
    file: `${[zh ? '星枢角色排行' : 'XingShu characters', ...where, name, stamp].filter(Boolean).join('_').replace(/[\\/:*?"<>|\s]+/gu, zh ? '' : '-')}.png`,
  };
}
