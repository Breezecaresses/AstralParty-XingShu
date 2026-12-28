import assert from 'node:assert/strict';
import { readView, SORTS, wireOf } from '../xs/web/stats/address.ts';
import { ranked, scaleOf } from '../xs/web/stats/facts.ts';
import { posterOf } from '../xs/web/stats/poster/plan.ts';
import type { GameMap, Hero, Stats } from '../xs/web/stats/types.ts';

const hero = (heroId: number, name: string, slang: string, picks: number, winRate: number, more: Partial<Hero> = {}): Hero => ({
  heroId, name, slang, aliases: [slang], matches: picks, picks, matchPresenceRate: picks / 1000, winRate, giveUpRate: 2.5,
  avgTurns: 9.84, avgDeaths: 0.46, avgDamage: 140, avgTaken: 10, avgHealing: 10, avgKills: 3, avgTransfer: 16.1, avgMovement: 60, avgMaxHit: 20, avgDiceSix: 2, avgAttack: 2.58, avgDefense: 1, avgMaxHp: 12, avgGold: 0,
  slotStats: [], topChips: [], career: { fightCount: picks * 2, ownedRate: 50, breakthroughRate: 0 }, ...more,
});
const gone = { matchPresenceRate: 0, avgTurns: null, avgDeaths: null, avgDamage: null, avgTransfer: null, avgAttack: null, giveUpRate: null } as unknown as Partial<Hero>;
const map = (arenaId: number, name: string): GameMap => ({ arenaId, name, matchCount: 50, winRate: 95, avgTurns: 9, topHeroes: [] });
const base = {
  generatedAt: '2026-12-25T04:39:00Z',
  cacheTtlSeconds: 600,
  overview: {
    uniqueMatches: 113_555, deepSampleMatches: 28_438, liveRoomsCount: 5513, chipSamplePlayers: 60, overallWinRate: 95.3, overallGiveUpRate: 2.6, avgTurns: 9.84, avgDeaths: 0.46, avgDamage: 140, avgTransfer: 16.1,
    avgAttack: 2.58, earliestMatchAt: 1719053172, latestMatchAt: 1798169607, modeBreakdown: { coop: 112_000, pvp: 1177, other: 0 }, slotTotals: [], recommendedMinMatches: 901,
  },
  heroes: [
    hero(1, '多萝西·海兹', '多萝西', 45_433, 97.1), hero(2, '芬妮', '侦探', 31_167, 92, { avgAttack: null as unknown as number }), hero(3, '吉尔·斯汀雷', '酒保', 831, 99.8), hero(4, '墨影', '墨影', 0, 0, { winRate: null, ...gone }),
  ],
  maps: [map(82016, '星趴·异变图书馆')], chips: [], synergies: [], dailyTrend: [],
} as unknown as Stats;
const poster = (search = '', zh = true) => {
  const { sort, up, ...view } = readView(new URLSearchParams(search), '2026-12');
  return posterOf({ stats: base, wire: wireOf({ sort, up, ...view }), sort, up, rows: ranked(base.heroes, sort, up, base.overview.recommendedMinMatches), zh });
};

/* -- 平常的样子（默认看合作局） -- */
{
  const { lines, where, columns, rows, average, cut, absent, counts, key, scale, file, notes, made } = poster();
  assert.deepEqual(lines, ['113,555 局里，', '多萝西出场最多。']);
  assert.equal(where, '合作局，数到 2026 年 12 月 25 日。按出场从多到少排。');
  assert.deepEqual(columns.map(({ name }) => name), ['出场', '出场率', '胜率', '平均伤害', '平均转账', '平均攻击力', '平均轮数', '平均被击倒', '中途离开', '生涯局数']);
  assert.deepEqual(columns.filter(({ on }) => on).map(({ name }) => name), ['出场']);
  assert.deepEqual(columns.filter(({ rough }) => rough).map(({ name }) => name), ['胜率'], '出场太少的，只有胜率写成灰色，和页面上的清单一样');
  assert.deepEqual(rows.map(({ name, called }) => [name, called]), [['多萝西', ''], ['芬妮', '侦探'], ['吉尔', '酒保']], '叫法和名字一样的不写');
  assert.deepEqual(rows[0].cells, ['45,433', '45.4%', '97.1%', '140', '16.1', '2.58', '9.84', '0.46', '2.5%', '90,866']);
  assert.equal(rows[1].cells[5], '—', '没有记录的写一横');
  assert.deepEqual(average.cells, ['', '', '95.3%', '140', '16.1', '2.58', '9.84', '0.46', '2.6%', '']);
  assert.deepEqual([cut, counts, key], [-1, true, '一格是 2,000 次出场'], '数次数的不用把出场少的分开，本来就在最后');
  assert.deepEqual([scale.unit, scale.of], [2000, 23]);
  assert.equal(absent, '这些条件下没有出场：墨影。');
  assert.equal(file, '星枢角色排行_合作局_出场_20261225.png');
  assert.equal(notes[0], '一共 113,555 局。同一局只算一次，不算电脑玩家。');
  assert.equal(notes[1], '出场率是 100 局里有几局见得到这个角色。');
  assert.match(made, / 的数据$/u);
}

/* -- 全部模式与其他模式 + 按新增扩展指标排序时自动带上该列 -- */
{
  const { where, file } = poster('mode=all');
  assert.equal(where, '全部对局，数到 2026 年 12 月 25 日。按出场从多到少排。');
  assert.equal(file, '星枢角色排行_出场_20261225.png');
  assert.match(poster('mode=other').where, /^其他模式，数到/u);
  const goldPoster = poster('sort=avgGold');
  assert.equal(goldPoster.columns[3].name, '结算星币');
  assert.equal(goldPoster.columns[3].on, true);
}

/* -- 收窄了的条件都写在标题下面，也写进文件名 -- */
{
  const { where, file, notes, cut, cutSaid, rows, counts, scale } = poster('difficulty=crazy&map=82016&month=2026-12&slot=front&sort=winRate');
  assert.equal(where, '疯狂难度，异变图书馆，2026 年 12 月，1、2 号位，数到 2026 年 12 月 25 日。按胜率从高到低排。');
  assert.equal(file, '星枢角色排行_疯狂难度_异变图书馆_2026年12月_1、2号位_胜率_20261225.png');
  assert.equal(notes[1], '出场率是 100 局里有几局是这个角色坐在这里。');
  assert.equal(notes[2], '选了地图时，没有记录地图的对局不算在内。');
  assert.deepEqual(rows.map(({ name, few, rough }) => [name, few, rough]), [['多萝西', false, false], ['芬妮', false, false], ['吉尔', true, true]], '出场太少的排在后面，胜率再高也一样');
  assert.deepEqual([cut, cutSaid, counts], [2, '出场不到 901 次的，数字仅供参考', false]);
  assert.ok(scale.line[1] <= 98 && scale.average === 95.3, '刻度不照出场太少的定');
}
/* -- 伤害看的是回放里有几次，胜率看的是出场几次 -- */
{
  const heroes = [hero(1, '甲', '甲', 45_433, 97, { deepSamples: 12, avgDamage: 900 }), hero(2, '乙', '乙', 300, 92, { deepSamples: 210, avgDamage: 100 }), hero(3, '丙', '丙', 9_000, 95, { deepSamples: 400, avgDamage: 200 })];
  const { rows, cut, cutSaid } = posterOf({ stats: { ...base, heroes }, wire: wireOf(readView(new URLSearchParams(''), '2026-12')), sort: 'avgDamage', up: false, rows: ranked(heroes, 'avgDamage', false, 901), zh: true });
  assert.deepEqual(rows.map(({ name, few, rough }) => [name, few, rough]), [['丙', false, false], ['乙', false, true], ['甲', true, false]]);
  assert.deepEqual([cut, cutSaid], [2, '有完整回放的出场不到 30 次的，数字仅供参考']);
}

/* -- 这些对局都没有完整回放：不点谁的名字，刻度两头也不写 0 和 1 -- */
{
  const heroes = base.heroes.slice(0, 3).map((one) => ({ ...one, avgDamage: null, deepSamples: 0 }));
  const { lines, ends, middle, cut } = posterOf({ stats: { ...base, heroes, overview: { ...base.overview, avgDamage: null } }, wire: wireOf(readView(new URLSearchParams(''), '2026-12')), sort: 'avgDamage', up: false, rows: ranked(heroes, 'avgDamage', false, 901), zh: true });
  assert.deepEqual([lines, ends, middle, cut], [['这些对局里，', '没有平均伤害的记录。'], ['', ''], '', -1], '一个数字都没有，也不写“仅供参考”');
}

/* -- 文件名里的日子照北京时间 -- */
{
  const named = (generatedAt: string) => posterOf({ stats: { ...base, generatedAt }, wire: wireOf(readView(new URLSearchParams(''), '2026-12')), sort: 'picks', up: false, rows: ranked(base.heroes, 'picks', false, 901), zh: true });
  assert.equal(named('2026-12-25T17:00:00Z').file, '星枢角色排行_合作局_出场_20261226.png');
  assert.deepEqual([named('').file, named('').made], ['星枢角色排行_合作局_出场.png', ''], '不知道是哪天的，不写');
}

assert.match(poster('days=7&difficulty=unknown').where, /^没有记录难度，近 7 天，数到/u, '不写成“没有记录难度难度”');
assert.match(poster('map=999').where, /^编号 999 的地图，/u);
assert.match(poster('mode=coop').where, /^合作局，数到/u);
assert.equal(posterOf({ stats: { ...base, heroes: base.heroes.slice(0, 3) }, wire: wireOf(readView(new URLSearchParams(''), '2026-12')), sort: 'picks', up: false, rows: ranked(base.heroes, 'picks', false, 901), zh: true }).absent, '', '都出场了就不写');
assert.match(poster('sort=avgTurns').where, /。按平均轮数从低到高排。$/u);
assert.match(poster('sort=careerFights&asc=1').where, /。按生涯局数从少到多排。$/u);
assert.equal(poster('sort=careerFights').key, '一格是 5,000 局');
assert.ok(poster('month=2026-12').notes.some((note) => note.includes('一个月从北京时间 1 日 0 点算到月底。')));

/* -- 玩家对战没有一起输赢 -- */
{
  const { where, columns, notes, file } = poster('mode=pvp&sort=winRate');
  assert.match(where, /^玩家对战，.+。按第一名的比例从高到低排。$/u);
  assert.equal(columns[2].name, '第一名');
  assert.ok(notes.includes('出场不到 901 次的角色，第一名的比例写成灰色，仅供参考。'));
  assert.equal(file, '星枢角色排行_玩家对战_第一名的比例_20261225.png');
}

/* -- 英文 -- */
{
  const { where, file, absent, average, columns, ends } = poster('sort=winRate', false);
  assert.equal(where, 'Co-op, up to Dec 25, 2026. Sorted by win rate, highest first.');
  assert.deepEqual([file, absent, average.name], ['XingShu-characters_Co-op_win-rate_20261225.png', 'Not picked: 墨影.', 'All characters']);
  assert.deepEqual(columns.map(({ name }) => name).slice(0, 3), ['Picks', 'Seen in', 'Win rate']);
  assert.ok(ends.every((words) => words.endsWith('%')));
}

/* -- 每一种排法都写得完整，文件名里没有系统不收的字 -- */
for (const zh of [true, false]) for (const sort of SORTS) for (const more of ['', '&asc=1', '&mode=pvp', '&difficulty=extreme&slot=2&days=30']) {
  const made = poster(`sort=${sort}${more}`, zh);
  const name = `${sort}${more} ${zh}`;
  assert.ok(made.rows.every(({ cells }) => cells.length === made.columns.length) && made.average.cells.length === made.columns.length, name);
  assert.equal(made.columns.filter(({ on }) => on).length, 1, name);
  assert.doesNotMatch(JSON.stringify({ ...made, rows: made.rows.map(({ cells }) => cells) }), /undefined|NaN|\[object/u, name);
  assert.match(made.file, /^[^\\/:*?"<>|\s]+\.png$/u, name);
  if (!zh) assert.doesNotMatch([made.where, made.key, made.middle, made.cutSaid, made.notesTitle, made.made, ...made.notes].join(), /[\u4e00-\u9fff]/u, name);
}

/* -- 只有出场太少的角色时，刻度照它们定 -- */
{
  const few = ranked([hero(3, '吉尔', '酒保', 5, 80), hero(5, '照', '小狐狸', 3, 60)], 'winRate', false, 901);
  assert.deepEqual(scaleOf(few, 'winRate', base.overview, 24).line, [60, 80]);
  const { line } = scaleOf(ranked([hero(3, '吉尔', '酒保', 5000, 100)], 'winRate', false, 901), 'winRate', base.overview, 24);
  assert.ok(line[1] === 100 && line[0] < 100, '比例不超出 100%');
}

console.log('[OK] 角色排行图：标题、条件、每一列、文件名');
