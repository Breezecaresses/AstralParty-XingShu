import assert from 'node:assert/strict';
import { filtersOf, type MapSort, monthNow, readView, toView, unseen, wireOf } from '../xs/web/stats/address.ts';
import * as f from '../xs/web/stats/facts.ts';
import { troubleOf } from '../xs/web/stats/trouble.ts';
import type { Day, GameMap, Hero, LevelRow, Pair } from '../xs/web/stats/types.ts';

/* ---- 地址里的参数 ---- */
const NOW = '2026-12';
const at = (search: string) => readView(new URLSearchParams(search), NOW);
const go = (search: string, change: Parameters<typeof toView>[1]) => toView(new URLSearchParams(search), change, NOW);
const plain = { tab: 'heroes', hero: 0, mode: 'coop', level: 'all', map: 0, mutator: 0, month: '', days: 0, slot: 'all', sort: 'picks', rank: 'picks', up: false };

/* -- 月份按北京时间分 -- */
assert.equal(monthNow(new Date('2026-12-31T15:59:59Z')), '2026-12');
assert.equal(monthNow(new Date('2026-12-31T16:00:00Z')), '2027-01', '北京时间已经是元旦');

/* -- 旧页面的每一种写法都认得 -- */
assert.deepEqual(at(''), plain);
for (const [tab, want] of [['heroes', 'heroes'], ['extreme', 'extreme'], ['overview', 'overview'], ['maps', 'maps'], ['meta', 'maps'], ['META', 'maps'], ['slots', 'slots'], ['synergy', 'synergy'], ['nope', 'heroes']]) assert.equal(at(`tab=${tab}`).tab, want, tab);
for (const level of ['extreme', 'crazy', 'nightmare', 'hard', 'normal', 'unknown', 'all']) assert.equal(at(`difficulty=${level}`).level, level);
assert.equal(at('difficulty=Crazy').level, 'crazy');
assert.equal(at('difficulty=5').level, 'all', '不认识的当全部');
for (const slot of ['all', 'front', 'back', '0', '1', '2', '3']) assert.equal(at(`slot=${slot}`).slot, slot);
assert.equal(at('slot=4').slot, 'all');
assert.equal(at('mode=pvp').mode, 'pvp');
assert.equal(at('mode=other').mode, 'other');
assert.equal(at('mode=all').mode, 'all');
assert.equal(at('mode=PVE').mode, 'coop');
assert.equal(at('map=12').map, 12);
assert.equal(at('map=12').mode, 'all', '旧链接只带地图号时保留全部模式，不误伤 PVP / 活动图');
for (const map of ['-1', '1.5', 'x', '', '99999999999']) assert.equal(at(`map=${map}`).map, 0, map);

/* 月份和天数 */
assert.equal(at('month=2026-10').month, '2026-10');
assert.equal(at('month=current').month, NOW);
assert.equal(at('month=this').month, NOW);
for (const month of ['all', '', '2026-13', '2026-00', '202610', '2026-1']) assert.equal(at(`month=${month}`).month, '', month);
for (const days of [7, 30, 90]) assert.equal(at(`days=${days}`).days, days);
for (const days of ['14', '0', '-7', 'x']) assert.equal(at(`days=${days}`).days, 0, days);
assert.deepEqual([at('month=2026-10&days=7').month, at('month=2026-10&days=7').days], ['2026-10', 0], '写了月份就不看天数');
assert.equal(at('month=2026-13&days=7').days, 7, '月份写错了，天数照样算');

/* 只有合作局分难度：两样都写着的，难度算数 */
assert.deepEqual([at('mode=pvp&difficulty=hard').mode, at('mode=pvp&difficulty=hard').level], ['coop', 'hard'], '只有合作局分难度');
assert.deepEqual([at('mode=all&difficulty=crazy').mode, at('mode=all&difficulty=crazy').level], ['coop', 'crazy'], '选了难度就自动切回合作局');
assert.deepEqual([at('mode=other&difficulty=normal').mode, at('mode=other&difficulty=normal').level], ['coop', 'normal']);

/* 排序是新加的 */
assert.deepEqual([at('sort=winRate').sort, at('sort=winRate').up], ['winRate', false]);
assert.deepEqual([at('sort=avgTurns').sort, at('sort=avgTurns').up], ['avgTurns', true], '回合越少越好，从小到大');
assert.equal(at('sort=avgTurns&asc=0').up, false);
assert.equal(at('sort=winRate&asc=1').up, true);
assert.equal(at('sort=constructor').sort, 'picks');

/* -- 换条件以后的地址 -- */
assert.equal(go('', {}), '', '默认的样子不写任何参数');
assert.equal(go('', { tab: 'maps' }), '?tab=maps');
assert.equal(go('tab=meta', {}), '?tab=maps', '旧叫法换成现在的');
assert.equal(go('tab=maps&month=2026-10', { tab: 'heroes' }), '?month=2026-10', '换一格，时间留着');
assert.equal(go('slot=front&sort=winRate&hero=129&difficulty=crazy', { tab: 'slots' }), '?difficulty=crazy&tab=slots', '号位、排序、哪个角色只在原来那一格有用');
assert.equal(go('difficulty=crazy', { mode: 'pvp' }), '?mode=pvp', '玩家对战没有难度');
assert.equal(go('difficulty=crazy', { mode: 'other' }), '?mode=other', '其他模式没有难度');
assert.equal(go('difficulty=crazy', { mode: 'all' }), '?mode=all', '切到全部模式时清掉难度');
assert.equal(go('mode=pvp', { level: 'hard' }), '?difficulty=hard', '选了难度就是看合作局（合作局是默认模式，不用重复写）');
assert.equal(go('mode=coop', { level: 'hard' }), '?difficulty=hard');
assert.equal(go('days=7', { month: '2026-11' }), '?month=2026-11');
assert.equal(go('month=2026-11', { days: 30 }), '?days=30');
assert.equal(go('month=2026-11', { month: '', days: 0 }), '');
assert.equal(go('month=current', { map: 3 }), '?month=2026-12&mode=coop&map=3', '“本月”写成是哪个月，过了月底链接还是同一份');
assert.equal(go('', { sort: 'avgTurns' }), '?sort=avgTurns', '头一次点从小到大，不用写');
assert.equal(go('sort=avgTurns', { up: false }), '?sort=avgTurns&asc=0');
assert.equal(go('sort=avgTurns&asc=0', { sort: 'winRate' }), '?sort=winRate', '换了一项，方向重新来');
assert.equal(go('sort=winRate&asc=1', { map: 3 }), '?sort=winRate&asc=1&mode=coop&map=3', '换别的条件，排法不变');
assert.equal(go('from=qq&tab=slots', { tab: 'synergy' }), '?from=qq&tab=synergy', '不认识的参数留着');
assert.equal(go('tab=maps', { tab: 'heroes', hero: 129 }), '?hero=129');
assert.equal(go('hero=129&slot=front', { hero: 0 }), '?slot=front', '从一个角色退回来，原来的号位还在');
assert.equal(at('tab=maps&hero=307').hero, 0, '哪个角色只有角色那一格认');

/* 从别的格点进来：那一格看不见的条件不跟着走，不然数字和刚才点的那一行对不上 */
const into = (search: string, change: Parameters<typeof toView>[1]) => go(search, { ...unseen(at(search)), ...change });
assert.equal(into('tab=maps&mode=pvp&month=2026-12', { tab: 'heroes', map: 82016 }), '?mode=coop&month=2026-12&map=82016', '地图那一格不看模式');
assert.equal(into('tab=maps&difficulty=hard&map=4', { tab: 'heroes', map: 82016, level: 'crazy' }), '?difficulty=crazy&map=82016');
assert.equal(into('tab=overview&mode=pvp&map=4', { tab: 'heroes', level: 'normal' }), '?map=4&difficulty=normal', '难度那一格看得见地图，地图留着');
assert.equal(into('tab=slots&mode=coop&difficulty=hard&map=4&days=7', { tab: 'heroes', hero: 129 }), '?difficulty=hard&map=4&days=7&hero=129', '号位那一格都看得见，都留着');
/* 顶部导航换格：当前页与目标页看不见的条件都不残留，避免隐藏难度反复复活 */
const navTo = (search: string, tab: Parameters<typeof toView>[1]['tab']) => go(search, { ...unseen(at(search)), ...unseen({ tab: tab!, hero: 0 }), tab, hero: 0 });
assert.equal(navTo('difficulty=crazy&hero=115', 'overview'), '?tab=overview', '进难度页清掉隐藏的疯狂难度');
assert.equal(navTo('difficulty=crazy&map=82016', 'maps'), '?tab=maps', '进地图页清掉隐藏的难度与地图');
assert.equal(navTo('tab=overview&difficulty=crazy', 'heroes'), '', '从难度页回角色页不再偷偷复活疯狂难度');

/* 写出来的再读一遍，还是同一个样子 */
for (const search of ['', 'mode=all', 'mode=other', 'tab=extreme', 'tab=extreme&mutator=60203', 'tab=extreme&map=82007&month=2026-12', 'tab=overview&days=30', 'tab=synergy&mode=pvp', 'difficulty=nightmare&map=4&month=2025-01&slot=3&sort=avgDeaths&asc=0', 'hero=308&mode=coop', 'map=81004', 'map=82012&difficulty=extreme&mutator=60201', 'sort=avgGold', 'sort=avgMaxHit']) {
  assert.deepEqual(readView(new URLSearchParams(go(search, {})), NOW), at(search), search);
  assert.equal(go(go(search, {}), {}), go(search, {}), search);
}

/* 极限页与地图畸变参数 */
assert.deepEqual([at('tab=extreme').mode, at('tab=extreme').level, at('tab=extreme').map, at('tab=extreme').mutator], ['coop', 'extreme', 82012, 0]);
assert.equal(go('', { tab: 'extreme' }), '?tab=extreme', '极限页默认即极限魔法学院，不冗余写 difficulty/map');
assert.equal(go('tab=extreme', { mutator: 60203 }), '?tab=extreme&mutator=60203');
assert.equal(go('tab=extreme&mutator=60203', { tab: 'heroes' }), '', '从极限页切回角色页不残留锁死的极限与畸变');
assert.equal(go('tab=extreme&mutator=60203', { tab: 'heroes', level: 'extreme', map: 82012, mutator: 60203 }), '?mutator=60203&difficulty=extreme&map=82012', '显式钻取时保留极限与畸变');
assert.equal(go('difficulty=extreme&map=82012&mutator=60201', { mode: 'pvp' }), '?map=82012&mode=pvp', '玩家对战清掉地图畸变');

/* -- 问服务器要哪一份 -- */
const wire = (search: string) => wireOf(at(search));
const whole = { slot: 'all', mode: 'all', difficulty: 'all', days: 0, arenaId: 0, month: '' };
const coopWhole = { ...whole, mode: 'coop' };
for (const tab of ['heroes', 'slots', 'synergy']) assert.deepEqual(wire(`tab=${tab}`), coopWhole, `${tab}：默认看合作局`);
assert.deepEqual(wire('tab=extreme'), { slot: 'all', mode: 'coop', difficulty: 'extreme', days: 0, arenaId: 82012, month: '' }, 'extreme：默认请求极限魔法学院');
assert.deepEqual(wire('tab=extreme&mutator=60203'), { slot: 'all', mode: 'coop', difficulty: 'extreme', days: 0, arenaId: 82012, month: '', mutator: 60203 });
for (const tab of ['overview', 'maps']) assert.deepEqual(wire(`tab=${tab}`), whole, `${tab}：难度与地图格看全模式`);
assert.deepEqual(wire('slot=front&difficulty=crazy&map=4&days=7'), { slot: 'front', mode: 'coop', difficulty: 'crazy', days: 7, arenaId: 4, month: '' });
assert.deepEqual(wire('mode=other&days=7'), { slot: 'all', mode: 'other', difficulty: 'all', days: 7, arenaId: 0, month: '' });
assert.deepEqual(wire('tab=overview&slot=front&difficulty=crazy&map=4&days=7'), { ...whole, days: 7, arenaId: 4 }, '难度这一格要看全部难度');
assert.deepEqual(wire('tab=maps&difficulty=crazy&map=4&mode=pvp&month=2026-10'), { ...whole, month: '2026-10' }, '地图这一格要看全部地图');
assert.equal(wire('hero=129&slot=front').slot, 'all', '一个角色的那一页要看四个号位');
for (const tab of ['heroes', 'extreme', 'overview', 'maps', 'slots', 'synergy'] as const) assert.ok(filtersOf({ tab, hero: 0 }).includes('time'), `${tab} 都能换时间`);

/* ---- 数字、排法和说法 ---- */
const hero = (heroId: number, name: string, picks: number, more: Partial<Hero> = {}): Hero => ({
  heroId, name, slang: name, aliases: [name], matches: picks, picks, matchPresenceRate: picks / 100, winRate: 90, giveUpRate: 2,
  avgTurns: 9, avgDeaths: 0.5, avgDamage: 100, avgTaken: 10, avgHealing: 10, avgKills: 3, avgTransfer: 10, avgMovement: 60, avgMaxHit: 20, avgDiceSix: 2, avgAttack: 2, avgDefense: 1, avgMaxHp: 12, avgGold: 0,
  slotStats: [0, 1, 2, 3].map((slot) => ({ slot, picks: picks / 4, winRate: 90, share: 25 })), topChips: [], career: { fightCount: picks * 10, ownedRate: 50, breakthroughRate: 0 }, ...more,
});

/* -- 数字 -- */
assert.equal(f.say(96702), '96,702');
assert.equal(f.pct(95.8), '95.8%');
assert.equal(f.pct(97), '97%');
assert.equal(f.pct(2.54), '2.5%');
assert.deepEqual([354, 141.4, 99.96, 16.2, 2.58, 0.3, 0].map(f.mean), ['354', '141', '99.96', '16.2', '2.58', '0.3', '0']);
assert.equal(f.shortName('多萝西·海兹'), '多萝西');
assert.equal(f.shortName('赛克斯'), '赛克斯');
assert.equal(f.shortName('·'), '·');
assert.equal(f.mapName('星趴·梦想号'), '梦想号');
assert.equal(f.mapName('梦想号-上层甲板'), '梦想号-上层甲板');
assert.deepEqual(['0', '3', 'front', 'back'].map((slot) => f.seatName(slot as '0', true)), ['1 号位', '4 号位', '1、2 号位', '3、4 号位']);

/* 接口的模式合计不跟着模式、难度变：只看玩家对战时，那里照样写着十一万局合作。 */
const modes = (coop: number, pvp: number, other = 0) => ({ modeBreakdown: { coop, pvp, other } });
assert.equal(f.isFight({ mode: 'pvp' }, modes(110978, 1177, 1400)), true);
assert.equal(f.isFight({ mode: 'all' }, modes(110978, 1177, 1400)), false);
assert.equal(f.isFight({ mode: 'all' }, modes(0, 619)), true, '选了一张玩家对战的地图');
assert.equal(f.isFight({ mode: 'all' }, modes(0, 0, 351)), false, '限时玩法照常算胜率');
assert.equal(f.isFight({ mode: 'coop' }, modes(0, 619)), false);
assert.equal(f.isFight({ mode: 'all' }, modes(0, 0)), false);

/* 某一天、某个月写不写胜率 */
assert.equal(f.isRated({ crazy: 3, unknown: 0 }, true), true);
assert.equal(f.isRated({ crazy: 0, unknown: 2 }, true), true, '没有记录难度的也是合作局');
assert.equal(f.isRated({ crazy: 0, unknown: 0 }, true), false, '只有玩家对战的那几个月，26.7% 不是胜率');
assert.equal(f.isRated({ crazy: 0, unknown: 0 }, false), true, '只看一张限时玩法的地图，照常写');
assert.equal(f.isRated(undefined, true), true, '旧接口不分的，照常写');

/* 英文里只有一个 */
assert.deepEqual([1, 0, 2, 1200].map((n) => f.matchesOf(n)), ['1 match', '0 matches', '2 matches', '1,200 matches']);
assert.equal(f.counted(1, 'time'), '1 time');

/* -- 每 100 局里有几局 -- */
assert.deepEqual(f.often(82), { of: 100, n: 82 });
assert.deepEqual(f.often(2), { of: 100, n: 2 });
assert.deepEqual(f.often(1.53), { of: 1000, n: 15 }, '1.5 不写成 2');
assert.deepEqual(f.often(0.2), { of: 1000, n: 2 });
assert.deepEqual(f.often(0.02), { of: 10_000, n: 2 });
assert.deepEqual(f.often(0.001), { of: 10_000, n: 1 }, '有就不写 0');
assert.deepEqual(f.often(0), { of: 10_000, n: 0 });
assert.deepEqual(f.often(100), { of: 100, n: 100 });

assert.deepEqual(f.shares([78344, 947, 1664, 14080, 558]), [81, 1, 2, 15, 1]);
assert.deepEqual(f.shares([1, 1, 1]), [34, 33, 33]);
assert.deepEqual(f.shares([1000, 1, 0]), [99, 1, 0], '有就至少一格');
assert.deepEqual(f.shares([0, 0]), [0, 0]);
assert.equal(f.shares([5, 3, 9, 1]).reduce((a, b) => a + b), 100);

/* -- 难度 -- */
const level = (key: LevelRow['key'], matches: number): LevelRow => ({ key, matches, winRate: 90, giveUpRate: 1, avgTurns: 9, avgDeaths: 1, avgDamage: 100 });
assert.equal(f.lostOf([level('crazy', 9), level('unknown', 596)]), 596);
assert.equal(f.lostOf(undefined), 0);
assert.deepEqual(f.levelRows([level('normal', 5), level('extreme', 0), level('unknown', 9), level('crazy', 7)]).map(({ key, matches }) => `${key} ${matches}`), ['extreme 0', 'crazy 7', 'nightmare 0', 'hard 0', 'normal 5'], '五种都在，没记录难度的不占一行');
assert.equal(f.levelRows([level('crazy', 7)])[0].winRate, null, '接口没有给的难度，不编数字');
assert.deepEqual(f.levelRows([level('unknown', 9), level('crazy', 0)]), [], '这张地图不分难度');
assert.deepEqual(f.levelRows(undefined), []);
assert.equal(f.levelName('crazy', true), '疯狂');
assert.equal(f.levelName('crazy', false), 'Insane');

/* -- 角色怎么排 -- */
const crowd = [hero(1, '甲', 5000, { winRate: 92 }), hero(2, '乙', 300, { winRate: 99, avgDeaths: 0.1 }), hero(3, '丙', 9000, { winRate: 95, avgDeaths: null }), hero(4, '丁', 0), hero(5, '戊', 9000, { winRate: 95, avgDeaths: 0.9 })];
const order = (...args: [Parameters<typeof f.ranked>[1], boolean]) => f.ranked(crowd, args[0], args[1], 767).map(({ hero: { name }, few }) => name + (few ? '少' : ''));
assert.deepEqual(order('picks', false), ['丙', '戊', '甲', '乙'], '没出场的不列；一样多的按编号');
assert.deepEqual(order('picks', true), ['乙', '甲', '丙', '戊'], '数次数的，少就是少，不用分开');
assert.deepEqual(f.ranked(crowd, 'picks', false, 767).map(({ rough }) => rough), [false, false, false, true], '胜率那一列还是要写成灰色');
assert.deepEqual(order('winRate', false), ['丙', '戊', '甲', '乙少'], '出场太少的放最后');
assert.deepEqual(order('winRate', true), ['甲', '丙', '戊', '乙少'], '倒过来排，出场太少的还是最后');
assert.deepEqual(order('avgDeaths', true), ['甲', '戊', '丙', '乙少'], '没有这一项的排在有的后面');
assert.deepEqual(f.ranked([hero(4, '丁', 0, { career: { fightCount: 7, ownedRate: 1, breakthroughRate: 0 } })], 'careerFights', false, 767).map(({ hero: { name } }) => name), ['丁'], '生涯局数和这些条件无关');

/* 伤害这些只在有完整回放的对局里算，攻击力只在看到过的房间里算：够不够看各自的次数 */
const seenIn = [hero(1, '甲', 9000, { deepSamples: 12, liveSamples: 400, avgDamage: 900, avgAttack: 1 }), hero(2, '乙', 300, { deepSamples: 30, liveSamples: 29, avgDamage: 100, avgAttack: 9 }), hero(3, '丙', 8000, { deepSamples: 500, liveSamples: 30, avgDamage: 200, avgAttack: 2 }), hero(4, '丁', 7000, { deepSamples: 0, liveSamples: 0, avgDamage: null, avgAttack: null })];
const sorted = (sort: Parameters<typeof f.ranked>[1]) => f.ranked(seenIn, sort, false, 767).map(({ hero: { name }, few }) => name + (few ? '少' : ''));
assert.deepEqual(sorted('avgDamage'), ['丙', '乙', '甲少', '丁少'], '出场再多，回放太少的也放后面；一次都没有的最后');
assert.deepEqual(sorted('avgAttack'), ['丙', '甲', '乙少', '丁少'], '正好 30 次的算够');
assert.deepEqual(sorted('winRate'), ['甲', '丙', '丁', '乙少'], '胜率看出场');
assert.equal(f.cutSaid('avgTurns', 767, true), '有完整回放的出场不到 30 次的，数字仅供参考');
assert.equal(f.cutSaid('avgGold', 767, true), '有结算星币记录的出场不到 30 次的，数字仅供参考');
assert.equal(f.cutSaid('avgAttack', 767, true), '在进行中的房间里见过不到 30 次的，数字仅供参考');
assert.equal(f.cutSaid('giveUpRate', 767, true), '出场不到 767 次的，数字仅供参考');
/* 结算星币按 30 次门槛（与其他 13 项每局平均一致），不再出现 1,090 场被踢出变成 /37 而回放 272 场仍在 /38 的割裂 */
const goldCrowd = [hero(1, '美咲', 16130, { avgGold: 26.1, goldSamples: 16130 }), hero(2, '吉尔', 1090, { avgGold: 16.8, goldSamples: 1090 }), hero(3, '新角色', 15, { avgGold: 99, goldSamples: 15 })];
assert.deepEqual(f.placeOf(goldCrowd, goldCrowd[0], 'avgGold', 1176), { place: 1, all: [26.1, 16.8] });

const named = f.ranked([hero(1, '樱羽艾玛', 900, { slang: '艾玛', aliases: ['樱羽艾玛', '樱羽', '艾玛'] }), hero(2, '帕露南', 800, { slang: '老板娘', aliases: ['帕露南', '商业之主', '老板娘'] }), hero(3, 'Z3000', 700, { slang: '垃圾桶', aliases: ['Z3000', '高达'] })], 'picks', false, 1);
assert.deepEqual(f.findHeroes(named, ' 艾玛 ').map(({ hero: { name }, called }) => [name, called]), [['樱羽艾玛', undefined]], '名字里就有，不用再说叫法');
assert.deepEqual(f.findHeroes(named, '老板').map(({ hero: { name }, called }) => [name, called]), [['帕露南', '老板娘']]);
assert.deepEqual(f.findHeroes(named, 'z30').map(({ hero: { name } }) => name), ['Z3000']);
assert.equal(f.findHeroes(named, '').length, 3);
assert.equal(f.findHeroes(named, '没有这个').length, 0);
assert.deepEqual(f.nicknames({ name: '樱羽艾玛', aliases: ['樱羽艾玛', '樱羽', '艾玛'] }), []);
assert.deepEqual(f.nicknames({ name: '帕露南', aliases: ['帕露南', '商业之主', '老板娘', '狐狸', '第四个'] }), ['商业之主', '老板娘', '狐狸']);

/* -- 刻度 -- */
assert.equal(f.unitOf(39361, 60), 1000);
assert.equal(f.unitOf(6868, 72), 100);
assert.equal(f.unitOf(40, 60), 1);
assert.deepEqual(f.squaresOf(2431, 100), { full: 24, part: 31 });
assert.deepEqual(f.squaresOf(2403, 100), { full: 24, part: 0 }, '3% 看不出来，不画');
assert.deepEqual(f.squaresOf(2398, 100), { full: 24, part: 0 }, '差一点点就满的画满');
assert.deepEqual(f.squaresOf(3, 100), { full: 0, part: 8 }, '再少也看得见');
assert.deepEqual(f.squaresOf(0, 100), { full: 0, part: 0 });
assert.deepEqual(f.lineOf([91.5, 98.1, 95], true), [90, 100]);
assert.deepEqual(f.lineOf([27.9, 354], false), [0, 400]);
assert.deepEqual(f.lineOf([0.16, 1.95], false), [0, 2]);
assert.deepEqual(f.lineOf([8.61, 10.63], false), [8, 11]);
assert.deepEqual(f.lineOf([99.2, 100], true), [99, 100]);
assert.deepEqual(f.lineOf([], true), [0, 100]);
for (const [values, rate] of [[[50], true], [[7], false], [[0], false], [[100, 100], true], [[0, 0], true]] as const) {
  const [from, to] = f.lineOf(values, rate);
  assert.ok(to > from, `${values}：线不能没有长短，${from} 到 ${to}`);
  for (const value of values) assert.ok(value >= from && value <= to, String(values));
}
assert.equal(f.spot(95, [90, 100]), 50);
assert.equal(f.spot(120, [90, 100]), 100);
assert.deepEqual([0, 7.9, 8, 39, 40, 58].map((share) => f.shade(share, f.SEAT_LINES)), [0, 0, 1, 2, 3, 4]);

const three = [hero(1, '甲', 10, { avgDamage: 50 }), hero(2, '乙', 10, { avgDamage: 90 }), hero(3, '丙', 10, { avgDamage: 90 }), hero(4, '丁', 0, { avgDamage: 999 }), hero(5, '戊', 10, { avgDamage: null })];
assert.deepEqual(f.placeOf(three, three[0], 'avgDamage', 5), { place: 3, all: [50, 90, 90] }, '没出场的、没有这一项的不比');
assert.equal(f.placeOf(three, three[1], 'avgDamage', 5)?.place, 1);
assert.equal(f.placeOf(three, three[2], 'avgDamage', 5)?.place, 1, '一样的并列');
assert.equal(f.placeOf(three, three[4], 'avgDamage', 5), null);
assert.deepEqual(f.placeOf(seenIn, seenIn[1], 'avgDamage', 767), { place: 2, all: [100, 200] }, '只和回放够多的比');
assert.deepEqual(f.placeOf(seenIn, seenIn[0], 'avgDamage', 767), { place: 0, all: [100, 200] }, '自己的回放太少，不排');
assert.deepEqual(f.placeOf(seenIn.slice(0, 2), seenIn[1], 'avgDamage', 767), { place: 0, all: [900, 100] }, '没有第二个够的，画得出别人在哪，不排名次');

/* -- 每天 -- */
const day = (matches: number, difficulties: Day['difficulties'] = {}, date = '2026-12-03'): Day => ({ date, matches, winRate: 90, giveUpRate: 1, difficulties });
assert.deepEqual(f.layersOf(day(100, { crazy: 60, normal: 20, unknown: 5 })), { extreme: 0, crazy: 60, nightmare: 0, hard: 0, normal: 20, none: 20, unknown: 0 }, '玩家对战单独算，不摊进各个难度');
assert.equal(f.layersOf(day(10, { crazy: 12 })).none, 0);
assert.deepEqual(f.towerOf(day(1000, { crazy: 600, normal: 200 }), 100), ['crazy', 'crazy', 'crazy', 'crazy', 'crazy', 'crazy', 'normal', 'normal', 'none', 'none']);
assert.deepEqual(f.towerOf(day(3, { normal: 3 }), 100), ['normal'], '有对局至少一格');
assert.deepEqual(f.towerOf(day(0), 100), []);
assert.equal(f.towerOf(day(6868, { crazy: 5537, nightmare: 70, hard: 88, normal: 1066, unknown: 6 }), 100).length, 69);
const month = Array.from({ length: 30 }, (_, i) => day(i === 20 ? 6868 : 400));
assert.deepEqual(f.cityOf(month, false), { wide: 3, unit: 100, rows: 23 });
assert.deepEqual(f.cityOf(month, true), { wide: 1, unit: 500, rows: 14 });
assert.equal(f.cityOf([...month, ...month, ...month], false).wide, 1);
assert.deepEqual([f.cityOf(month.slice(-8), false).wide, f.cityOf(month.slice(-8), true).wide, f.cityOf(month.slice(-14), false).wide], [10, 3, 6], '只有几天的，楼宽一点');
assert.deepEqual(f.cityOf([], false), { wide: 10, unit: 1, rows: 1 });
assert.equal(f.dayName('2026-12-03', true), '12 月 3 日');
assert.equal(f.dayName('2026-12-03', false), 'Dec 3');
assert.equal(f.monthName('2026-01', true), '2026 年 1 月');
assert.equal(f.monthName('2026-01', false), 'January 2026');
assert.equal(f.monthName('2026-01', false, true), 'Jan 2026');
const days = (start: string, n: number) => Array.from({ length: n }, (_, i) => ({ date: new Date(Date.parse(start) + i * 86_400_000).toISOString().slice(0, 10) }));
const ticks = (start: string, n: number, slim = false) => f.ticksOf(days(start, n), true, slim).map((text, i) => (text ? `${i}:${text}` : '')).filter(Boolean);
assert.deepEqual(ticks('2026-11-24', 30), ['0:11 月', '7:12 月', '11:5', '16:10', '21:15', '26:20']);
assert.deepEqual(ticks('2026-12-01', 31), ['0:12 月', '4:5', '9:10', '14:15', '19:20', '24:25']);
assert.deepEqual(ticks('2026-11-24', 30, true), ['0:11 月', '7:12 月', '16:10', '26:20']);
assert.deepEqual(ticks('2026-11-29', 30), ['2:12 月', '6:5', '11:10', '16:15', '21:20', '26:25'], '开头离下个月太近，只写后面那个');
assert.deepEqual(ticks('2026-10-01', 92), ['0:10 月', '31:11 月', '61:12 月']);
assert.deepEqual(ticks('2026-12-18', 7), ['0:12 月 18 日', '1:19', '2:20', '3:21', '4:22', '5:23', '6:24'], '只有几天的，每天都写');
assert.deepEqual(ticks('2026-11-29', 4, true), ['0:11 月 29 日', '1:30', '2:12 月 1 日', '3:2']);
assert.deepEqual(ticks('2026-11-30', 3, true), ['0:30', '1:12 月 1 日', '2:2'], '两个带月份的挨着，只写后面那个');
assert.deepEqual(ticks('2026-12-25', 1), ['0:12 月 25 日']);
assert.deepEqual(ticks('2026-12-03', 12, true), ['0:12 月', '7:10'], '手机上放不下每一天');
assert.deepEqual(f.ticksOf([{ date: '2026-08-20' }, { date: '2026-08-25' }, { date: '2026-08-27' }, { date: '2026-08-30' }, { date: '2026-10-03' }, { date: '2026-10-05' }], true, false), ['8 月 20 日', '25', '27', '30', '10 月 3 日', '5'], '日子隔着的，每个月的头一个写月份');
assert.deepEqual(f.daysOf([day(5, {}, '2026-11-28'), day(9, {}, '2026-12-01'), { ...day(0, {}, '2026-12-02'), isFuture: true }]).map(({ date, matches }) => `${date.slice(5)}:${matches}`), ['11-28:5', '11-29:0', '11-30:0', '12-01:9'], '空着的日子补上，还没到的去掉');
assert.deepEqual(f.daysOf([day(2, {}, '2026-12-03'), day(1, {}, '2026-08-01')]).map(({ date }) => date), ['2026-08-01', '2026-12-03'], '隔得太远的不补，先后照日子排');
assert.deepEqual(f.daysOf([]), []);
const eight = Array.from({ length: 8 }, (_, i) => day(i + 1, {}, `2026-12-${18 + i}`));
assert.deepEqual(f.daysOf(eight, 7).map(({ date }) => date.slice(8)), ['19', '20', '21', '22', '23', '24', '25'], '近 7 天就是 7 个日子，头上那半天不画');
assert.equal(f.daysOf(eight).length, 8);
assert.deepEqual(f.daysOf([day(1, {}, '2026-12-18'), day(2, {}, '2026-12-24'), day(3, {}, '2026-12-25')], 7).map(({ matches }) => matches), [2, 3]);
assert.equal(f.noneName([day(10, { crazy: 8, unknown: 2 })], true), '没有记录难度');
assert.equal(f.noneName([day(10, { crazy: 8 }), day(5, { crazy: 5 })], true), '不分难度');
assert.equal(f.noneName([day(10, { crazy: 8, unknown: 1 }), day(3, { crazy: 3 })], true), '其他', '没有记录难度的，和玩家对战，都在这一层');
const span = (start: string, n: number, wire: Partial<Parameters<typeof f.cityTitle>[1]> = {}) => f.cityTitle(days(start, n), { days: 0, month: '', ...wire }, true);
assert.equal(span('2026-11-26', 30), '11 月 26 日到 12 月 25 日，每天打了多少局');
assert.equal(span('2026-12-19', 7, { days: 7 }), '近 7 天，每天打了多少局');
assert.equal(span('2026-11-26', 30, { days: 90 }), '11 月 26 日到 12 月 25 日，每天打了多少局', '近 90 天只给得出 30 天，不写成 90 天');
assert.equal(span('2026-12-01', 25, { month: '2026-12' }), '2026 年 12 月，每天打了多少局');
assert.equal(span('2026-12-03', 1), '12 月 3 日打了多少局');

/* -- 地图 -- */
const map = (arenaId: number, name: string, matchCount: number, levels: Record<string, [number, number]> = {}): GameMap => ({
  arenaId, name, matchCount, winRate: 90, topHeroes: [],
  difficultyBreakdown: Object.fromEntries(Object.entries(levels).map(([key, [n]]) => [key, n])),
  difficultyDetails: Object.entries(levels).map(([key, [n, winRate]]) => ({ key: key as LevelRow['key'], matchCount: n, winRate })),
});
const maps = [map(81004, '十字路口站', 500, { crazy: [0, 0], unknown: [500, 25] }), map(82016, '异变图书馆', 5000, { crazy: [4000, 96], normal: [1000, 99] }), map(82015, '园林中庭', 800, { crazy: [700, 93.4], normal: [100, 20] }), map(82001, '没人打的', 90, { crazy: [90, 10] }), map(102, '浣熊', 0)];
assert.deepEqual(f.splitMaps(maps).coop.map(({ name }) => name), ['异变图书馆', '园林中庭', '没人打的']);
assert.deepEqual(f.splitMaps(maps).other.map(({ name }) => name), ['十字路口站'], '一局都没打完的不列');
assert.equal(f.hardestMap(f.splitMaps(maps).coop)?.map.name, '园林中庭', '局数太少的不比');
assert.equal(f.hardestMap(f.splitMaps(maps).coop)?.level, 'crazy', '比打得最多的那个难度');
{
  const one = (arenaId: number, matchCount: number, crazy?: [number, number | null]) => ({ arenaId, name: `图 ${arenaId}`, matchCount, difficultyDetails: crazy ? [{ key: 'crazy', matchCount: crazy[0], winRate: crazy[1] }] : [] }) as unknown as GameMap;
  const list = [one(1, 900, [500, 80]), one(2, 800), one(3, 700, [300, 60]), one(4, 600, [9, 10]), one(5, 500, [200, 95])];
  const ids = (rank: MapSort, up: boolean) => f.rankMaps(list, rank, up).map(({ arenaId }) => arenaId);
  assert.deepEqual(ids('crazy', true), [3, 1, 5, 4, 2], '胜率低的在前；局数太少的在后面，没有这种难度的在最后');
  assert.deepEqual(ids('crazy', false), [5, 1, 3, 4, 2]);
  assert.deepEqual(ids('picks', false), [1, 2, 3, 4, 5]);
  assert.deepEqual(ids('picks', true), [5, 4, 3, 2, 1]);
  assert.deepEqual(list.map(({ arenaId }) => arenaId), [1, 2, 3, 4, 5], '不改原来的那一份');
  // 地图那一格的排法和角色的排法写在同一个参数里，互不相干。
  assert.equal(at('tab=maps&sort=crazy').rank, 'crazy');
  assert.equal(at('tab=maps&sort=crazy').up, true, '没有写从哪头排起时，最难的在最前');
  assert.equal(at('tab=maps&sort=winRate').rank, 'picks');
  assert.equal(at('sort=crazy').sort, 'picks');
  const from = new URLSearchParams('tab=maps');
  assert.equal(toView(from, { rank: 'crazy' }, NOW), '?tab=maps&sort=crazy');
  assert.equal(toView(new URLSearchParams('tab=maps&sort=crazy'), { up: false }, NOW), '?tab=maps&sort=crazy&asc=0');
  assert.equal(toView(new URLSearchParams('tab=maps&sort=crazy&asc=0'), { rank: 'picks' }, NOW), '?tab=maps');
  assert.equal(toView(new URLSearchParams('tab=maps&sort=crazy'), { tab: 'heroes', map: 82016 }, NOW), '?mode=coop&map=82016', '点进角色以后，地图的排法不跟过去');
}
assert.equal(f.hardestMap([map(5, '甲', 900, { crazy: [900, 95] }), map(6, '乙', 100, { crazy: [100, 90] })])?.map.name, '乙', '正好 100 局的也比');
assert.equal(f.hardestMap([maps[1]]), null, '只有一张，没有最难');
assert.equal(f.hardestMap([]), null);
assert.deepEqual(f.mapChoices({ maps, mapDifficultyMatrix: undefined }, 'normal').map(({ name }) => name), ['异变图书馆', '十字路口站', '园林中庭', '没人打的'], '选了普通，按普通的局数排');

/* -- 号位 -- */
const seated = [hero(1, '甲', 100, { slotStats: [{ slot: 0, picks: 90, winRate: 90, share: 90 }, { slot: 1, picks: 10, winRate: 90, share: 10 }] }), hero(2, '乙', 200, { slotStats: [{ slot: 1, picks: 200, winRate: 90, share: 100 }] })];
assert.deepEqual(f.bySeat(seated, 0).map(({ name }) => name), ['甲']);
assert.deepEqual(f.bySeat(seated, 1).map(({ name }) => name), ['乙', '甲']);
assert.deepEqual(f.seatsOf(seated[1]).map(({ picks }) => picks), [0, 200, 0, 0], '四个位子总是齐的');
/* 美咲实测四号位（612/824/6375/8319）旧版 Math.round 会加出 101%，seatPercents 必须恒为 100% */
assert.equal(f.seatPercents([
  { picks: 612, share: 3.8 }, { picks: 824, share: 5.1 }, { picks: 6375, share: 39.5 }, { picks: 8319, share: 51.6 },
]).reduce((a, b) => a + b), 100);

/* -- 组合和筹码 -- */
const pair = (heroA: number, nameA: string, heroB: number, nameB: string, matches: number, winRate: number): Pair => ({ heroA, nameA, heroB, nameB, matches, winRate, pickRate: 1 });
const pairs = [pair(1, '甲', 2, '乙', 10, 99), pair(3, '丙', 1, '甲', 30, 90), pair(2, '乙', 3, '丙', 30, 95)];
assert.deepEqual(f.byPair(pairs, false).map(({ nameA, nameB }) => nameA + nameB), ['乙丙', '丙甲', '甲乙']);
assert.deepEqual(f.byPair(pairs, true).map(({ nameA, nameB }) => nameA + nameB), ['甲乙', '乙丙', '丙甲']);
assert.deepEqual(f.matesOf(pairs, 1).map(({ id, name }) => [id, name]), [[3, '丙'], [2, '乙']]);
/* 接口给的是两份各 16 对混在一起的：局数多的那 16 对，胜率高的那 16 对 */
const mixed = Array.from({ length: 30 }, (_, i) => pair(i, `甲${i}`, 99, '乙', 1000 - i * 10, 60 + i));
assert.deepEqual(f.byPair(mixed, false).map(({ heroA }) => heroA), Array.from({ length: 16 }, (_, i) => i), '第 17 对往后排不准，不列');
assert.deepEqual(f.byPair(mixed, true).map(({ heroA }) => heroA), Array.from({ length: 16 }, (_, i) => 29 - i));
assert.equal(f.matesOf(mixed, 29).length, 0, '只在局数最多的 16 对里找');
assert.equal(f.kindOf('Tank'), 'Defense', '以前的叫法也认');
assert.equal(f.kindOf('没见过的'), 'Generic');
assert.equal(f.chipsLike([{ quality: '金', tag: 'Tank' }, { quality: '紫', tag: 'Defense' }, { quality: '金', tag: 'Attack' }], '', 'Defense').length, 2);
assert.equal(f.chipsLike([{ quality: '金', tag: 'Tank' }, { quality: '紫', tag: 'Defense' }], '金', 'Defense').length, 1);
assert.equal(f.chipText("攻击力+2。\n挑战怪物后，消耗4层<img src='ui://xuaw6o8jy4hks8r' width='32' height='32'/>：造成伤害。"), '攻击力+2。挑战怪物后，消耗4层充能：造成伤害。');
assert.equal(f.chipText("获得<img src='ui://xuaw6o8jkva0b0' width='32' height='32'/>和<img src='ui://xuaw6o8jkva0b1' width='32' height='32'/>、<img src='ui://xuaw6o8jkva0b2' width='32' height='32'/>"), '获得治愈和标记、星光');
assert.equal(f.chipText("[color=#fff]造成{damage=2}点[/color]<img src='ui://xuaw6o8jnobody1' width='32'/>"), '造成2点', '认不出的图标去掉');

/* -- 时间 -- */
assert.equal(f.dateAt(1797988436), '2026-12-23');
assert.equal(f.dateAt(Date.parse('2026-12-31T16:00:00Z') / 1000), '2027-01-01', '按北京时间');
assert.equal(f.longDate('2024-06-22', true), '2024 年 6 月 22 日');
const months = [{ month: '2026-11', matches: 5, winRate: 1, giveUpRate: 1 }, { month: '2026-12', matches: 5, winRate: 1, giveUpRate: 1 }, { month: '2026-10', matches: 0, winRate: null, giveUpRate: null }];
assert.deepEqual(f.monthChoices(months, ''), ['2026-12', '2026-11']);
assert.deepEqual(f.monthChoices(months, '2025-03'), ['2026-12', '2026-11', '2025-03'], '地址里写着的也放进去');

/* -- 最上面两行 -- */
const say = (...args: Parameters<typeof f.heroesTitle>) => f.heroesTitle(...args).join('');
const ranked = f.ranked([hero(1, '多萝西·海兹', 9000, { winRate: 97.1, avgTurns: 8.6 }), hero(2, '芬妮', 5000, { winRate: 92, avgTurns: 10.2 })], 'picks', false, 1);
const by = (sort: Parameters<typeof say>[2]['sort'], more: Partial<Parameters<typeof say>[2]> = {}) => say(ranked, 96702, { sort, up: false, fight: false, slot: 'all', ...more }, true);
assert.equal(by('picks'), '96,702 局里，多萝西出场最多。');
assert.equal(by('avgTurns'), '打得最久的是多萝西，平均 8.6 轮。', '标题里的数带着单位');
assert.ok(['avgDamage', 'avgTransfer', 'avgAttack', 'avgDeaths'].every((sort) => /(?:每局|平均) [\d.]+ (?:点|星币|次)。$/u.test(f.heroesTitle([{ hero: hero(1, '甲', 9, { avgDamage: 5, avgTransfer: 5, avgAttack: 5, avgDeaths: 5 }), few: false, rough: false }], 9, { sort: sort as 'avgDamage', up: false, fight: false, slot: 'all' }, true).join(''))));
assert.equal(by('picks', { slot: '2' }), '3 号位上，多萝西出场最多。');
assert.equal(by('picks', { slot: 'front', up: true }), '1、2 号位上，多萝西出场最少。');
assert.equal(by('winRate'), '胜率最高的是多萝西，97.1%。');
assert.equal(by('winRate', { fight: true }), '最常拿第一名的是多萝西，97.1%。');
assert.equal(by('avgTurns', { up: true }), '结束得最快的是多萝西，平均 8.6 轮。');
assert.equal(by('careerFights'), '玩家的生涯里，多萝西上场最多。');
assert.equal(say([], 0, { sort: 'picks', up: false, fight: false, slot: 'all' }, true), '这些条件下，还没有收录对局。');
/* 说不出谁最突出的，照实说，不点谁的名字 */
const crowdSaid = (heroes: Hero[], sort: Parameters<typeof say>[2]['sort'], zh = true, fight = false) => say(f.ranked(heroes, sort, false, 767), 100, { sort, up: false, fight, slot: 'all' }, zh);
const none = { deepSamples: 0, liveSamples: 0, avgDamage: null, avgAttack: null };
assert.equal(crowdSaid([hero(1, '甲', 900, none), hero(2, '乙', 800, none)], 'avgDamage'), '这些对局里，没有平均伤害的记录。');
assert.equal(crowdSaid([hero(1, '甲', 900, { deepSamples: 9 }), hero(2, '乙', 800, { deepSamples: 3 })], 'avgDamage'), '这些对局里，平均伤害的样本还太少。');
assert.equal(crowdSaid([hero(1, '甲', 900, { deepSamples: 90, avgTransfer: 0 }), hero(2, '乙', 800, { deepSamples: 90, avgTransfer: 0 }), hero(3, '丙', 800, { deepSamples: 2, avgTransfer: 7 })], 'avgTransfer'), '各角色的平均转账都是 0。', '玩家对战里不能转账');
assert.equal(crowdSaid([hero(1, '甲', 3), hero(2, '乙', 3)], 'picks'), '各角色的出场都是 3 次。');
assert.equal(crowdSaid([hero(1, '甲', 900)], 'winRate'), '胜率最高的是甲，90%。', '只有一个角色，照常说');
assert.equal(crowdSaid([hero(1, '甲', 9), hero(2, '乙', 8)], 'winRate', true, true), '这些对局里，第一名的比例的样本还太少。');
assert.deepEqual(f.heroesTitle(f.ranked([hero(1, 'A', 900, none)], 'avgDamage', false, 1), 9, { sort: 'avgDamage', up: false, fight: false, slot: 'all' }, false), ['No record of damage', 'in these matches.']);
assert.deepEqual(f.heroesTitle(f.ranked([hero(1, 'A', 900, { deepSamples: 2 })], 'avgDeaths', false, 1), 9, { sort: 'avgDeaths', up: false, fight: false, slot: 'all' }, false), ['Too few samples here', 'to compare times downed.']);
assert.equal(f.scaleOf(f.ranked([hero(1, '甲', 900, none)], 'avgDamage', false, 1), 'avgDamage', { avgDamage: null } as never, 24).empty, true, '一个数都没有，刻度两头不写字');
assert.deepEqual(f.scaleOf(f.ranked(seenIn, 'avgDamage', false, 767), 'avgDamage', { avgDamage: 150 } as never, 24).line, [100, 200], '回放太少的 900 不把刻度撑开');
assert.deepEqual(f.heroTitle(hero(1, '赛克斯', 25435, { matchPresenceRate: 26.3 }), true), ['每 100 局里，', '有 26 局见得到赛克斯。']);
assert.deepEqual(f.heroTitle(hero(1, '吉尔·斯汀雷', 719, { matchPresenceRate: 0.74 }), true), ['每 1,000 局里，', '有 7 局见得到吉尔。']);
assert.deepEqual(f.heroTitle(hero(1, '赛克斯', 0, { matchPresenceRate: 0 }), true), ['这些条件下，', '赛克斯没有出场。']);
assert.equal(f.versus(97.1, 95.8, true), '比平均高 1.3 个百分点');
assert.equal(f.versus(95.8, 95.8, true), '和平均一样');
assert.equal(f.versus(null, 95.8, true), '');
assert.deepEqual(f.levelsTitle([level('crazy', 82), level('normal', 15)], 100, 0, true), ['每 100 局里，', '有 82 局打的是疯狂。']);
assert.deepEqual(f.levelsTitle([level('crazy', 1), level('normal', 99)], 100, 0, false), ['In every 100 matches,', '99 are on Normal.']);
assert.deepEqual(f.levelsTitle([], 502, 0, true), ['这些对局，', '不分难度。']);
assert.deepEqual(f.levelsTitle([], 502, 498, true), ['这些对局，', '没有记录难度。'], '很早的月份');
assert.deepEqual(f.levelsTitle([level('crazy', 82)], 82, 0, true), ['这些对局，', '打的都是疯狂。']);
assert.deepEqual(f.mapsTitle([maps[0]], 500, true), ['这些对局，', `都在${f.mapName(maps[0].name)}。`]);
assert.deepEqual(f.levelsTitle([], 0, 0, true), ['这些条件下，', '还没有收录对局。']);
assert.deepEqual(f.mapsTitle(maps, 6400, true), ['每 100 局里，', '有 78 局在异变图书馆。'], '只在知道地图的对局里算');
assert.deepEqual(f.mapsTitle([], 502, true), ['这些对局，', '没有记录在哪张地图。'], '有对局，不写成还没有收录');
assert.deepEqual(f.mapsTitle([{ ...maps[0], matchCount: 0 }], 502, true), ['这些对局，', '没有记录在哪张地图。'], '列着地图，一局都没有');
assert.deepEqual(f.seatsTitle(0, seated[0], true), ['1 号位上，', '甲坐得最多。']);
assert.deepEqual(f.pairsTitle(pairs[1], false, true), ['丙和甲，', '一起打了 30 局。']);
assert.deepEqual(f.pairsTitle(undefined, false, true), ['这些条件下，', '还没有够多的组合。']);
for (const zh of [true, false]) for (const [first, second] of [f.heroTitle(hero(1, 'A', 5), zh), f.pairsTitle(pairs[0], true, zh), f.mapsTitle([], 0, zh), f.seatsTitle(2, undefined, zh)]) assert.ok(first && second && !/undefined|NaN|null/u.test(first + second));

/* -- 右边说的话 -- */
const usual = { average: 95.3, fight: false, slot: 'all' as const };
assert.equal(f.heroSaid(hero(1, '赛克斯', 25435, { matchPresenceRate: 26.3, winRate: 95.9 }), usual, true), '出场 25,435 次，每 100 局里有 26 局见得到。胜率 95.9%，比平均高 0.6 个百分点。');
assert.equal(f.heroSaid(hero(1, '赛克斯', 25435, { winRate: 95.3 }), { ...usual, slot: '2' }, true), '出场 25,435 次。胜率 95.3%，和平均一样。', '选了号位，不说几局里见得到');
assert.equal(f.heroSaid(hero(1, '赛克斯', 90, { winRate: 30 }), { average: 25.8, fight: true, slot: '0' }, true), '出场 90 次。第一名的比例 30%，局数太少，仅供参考。', '不到 100 次的不和平均比');
assert.equal(f.heroSaid(hero(1, '赛克斯', 100, { winRate: 30 }), { average: 25.8, fight: true, slot: '0' }, true), '出场 100 次。第一名的比例 30%，比平均高 4.2 个百分点。');
assert.equal(f.heroSaid(hero(1, 'A', 1, { winRate: 100, matchPresenceRate: 1 }), usual, false), 'Picked 1 time, in 10 of every 1,000 matches. Win rate 100%, from very few matches.');
assert.equal(f.heroSaid(hero(1, '赛克斯', 0), usual, true), '这些条件下没有出场。');
assert.equal(f.careerSaid(hero(1, 'A', 5, { career: { fightCount: 81815, ownedRate: 83, breakthroughRate: 89.7 } }), true), '玩家的生涯里，一共上场 81,815 局。同步过游戏数据的账号里，83% 拥有这个角色，其中 89.7% 完成了最终突破。');
assert.ok(!f.careerSaid(hero(1, 'A', 5), true).includes('突破'), '没有突破的角色不提');
assert.equal(f.levelSaid(level('crazy', 80), 100, true), '每 100 局里有 80 局。胜率 90%，平均打 9 轮，1% 的人中途离开。');
assert.equal(f.levelSaid(level('crazy', 80), 80, true), '这 80 局都是。胜率 90%，平均打 9 轮，1% 的人中途离开。');
assert.equal(f.levelSaid(f.levelRows([level('crazy', 80)])[0], 100, true), '极限难度限时开启，这些条件下尚未收录对局。');
assert.equal(f.levelSaid(f.levelRows([level('crazy', 80)])[2], 100, true), '这些条件下尚未收录对局。');
const seats4 = (rates: (number | null)[]) => rates.map((winRate, slot) => ({ slot, picks: 9, winRate }));
assert.equal(f.seatSaid(1, seats4([95.1, 95.3, 95.5, 95.2]), false, true), '坐这个位子的人，胜率是 95.3%。四个位子几乎一样，都在 95.1% 到 95.5% 之间。');
assert.equal(f.seatSaid(1, seats4([25, 31, 22, 22]), true, true), '坐这个位子的人，第一名的比例是 31%。四个位子从 22% 到 31%。');
assert.equal(f.seatSaid(1, seats4([96.52, 96.48, 96.5, 96.51]), false, true), '四个位子的胜率都是 96.5%。', '写出来一样的，不说从 96.5% 到 96.5%');
assert.equal(f.seatSaid(1, seats4([null, null, null, null]), false, true), '');
const duo: Pair = { heroA: 1, nameA: '甲', heroB: 2, nameB: '乙', matches: 28602, winRate: 97.1, pickRate: 25.19 };
assert.equal(f.pairSaid(duo, usual, true), '一起打了 28,602 局，每 100 局里有 25 局。胜率 97.1%，比平均高 1.8 个百分点。');
assert.match(f.pairSaid({ ...duo, matches: 100 }, usual, true), /比平均高/u, '正好 100 局的也和平均比');
assert.equal(f.pairSaid({ ...duo, winRate: 0 }, { average: 25, fight: true }, true), '一起打了 28,602 局，每 100 局里有 25 局。', '玩家对战里两个人一起的胜率总是 0，不写');
const board = (more: Partial<GameMap>): GameMap => ({ arenaId: 1, name: '游乐园', matchCount: 50, winRate: 25, avgTurns: 18.7, topHeroes: [], ...more });
assert.equal(f.mapSaid(board({ coopMatchCount: 50, winRate: 95.9 }), 100, true), '每 100 局里有 50 局在这里打。胜率 95.9%，平均打 18.7 轮。');
assert.equal(f.mapSaid(board({ pvpMatchCount: 50 }), 100, true), '每 100 局里有 50 局在这里打。平均打 18.7 轮。', '玩家对战的地图不写第一名的比例');
assert.equal(f.mapSaid(board({ winRate: null, avgTurns: null }), 50, true), '这 50 局都在这里打。');
assert.equal(f.mapSaid(board({ winRate: null, avgTurns: null }), 100, true), '每 100 局里有 50 局在这里打。');
assert.equal(f.mapSaid(board({ winRate: null, avgTurns: null }), 100, false), '50 of every 100 matches are played here.');
assert.equal(f.mapSaid(board({ winRate: null, avgTurns: null, matchCount: 1 }), 1, false), 'The only match is played here.');

/* 页尾 */
const sum = { uniqueMatches: 100, deepSampleMatches: 28, liveRoomsCount: 5, chipSamplePlayers: 60, overallWinRate: 95, overallGiveUpRate: 2, avgTurns: 9, avgDeaths: 1, avgDamage: 100, avgTransfer: 1, avgAttack: 2, earliestMatchAt: 1719053172, latestMatchAt: 1798169607, modeBreakdown: { coop: 100, pvp: 0, other: 0 }, difficultySummary: [level('crazy', 100)], slotTotals: [], recommendedMinMatches: 9 };
const wire0 = { month: '', mode: 'all' as const, arenaId: 0 };
const told = (part: Parameters<typeof f.notesOf>[0], more: { sum?: object; wire?: object; pairs?: Pair[]; hero?: Hero; zh?: boolean } = {}) => f.notesOf(part, { overview: { ...sum, ...more.sum }, maps: [board({})], synergies: more.pairs ?? mixed }, { ...wire0, ...more.wire }, more.zh ?? true, more.hero);
const parts = ['heroes', 'hero', 'overview', 'maps', 'slots', 'synergy'] as const;
for (const zh of [true, false]) for (const part of parts) {
  for (const more of [{ wire: { month: '2026-12' } }, { sum: { deepSampleMatches: 0, liveRoomsCount: 0, chipSamplePlayers: 0 }, pairs: [] }, { hero: hero(1, '甲', 5, { deepSamples: 1, liveSamples: 1 }), wire: { arenaId: 82016, mode: 'pvp' } }]) {
    const notes = told(part, { ...more, zh });
    assert.ok(notes.length >= 2 && notes.every((note) => note && !/undefined|NaN|null|\[object/u.test(note)), notes.join());
    if (!zh) assert.doesNotMatch(notes.join(), /[\u4e00-\u9fff]|\b1 (?:times|matches|rooms)\b/u, '英文里没有中文，也没有“1 matches”');
  }
  assert.deepEqual(told(part, { sum: { uniqueMatches: 0 }, zh }), [], '一局都没有，不用解释');
}
assert.ok(told('maps').includes('有 50 局不知道是在哪张地图上打的，没有列出来。'));
assert.ok(!told('maps', { sum: { uniqueMatches: 50 } }).some((note) => note.includes('不知道')), '都知道地图的不写“有 0 局”');
assert.ok(!told('heroes').join('').includes('北京时间'), '没有选月份，不用说一个月怎么算');
assert.ok(told('heroes', { wire: { arenaId: 4 } }).includes('选了地图时，没有记录地图的对局不算在内。'));
assert.ok(!told('heroes').join('').includes('选了地图'));
assert.ok(told('heroes').includes('伤害、单次最高、击倒、承伤、治疗、被击倒、转账、步数、投出 6 点和轮数，只在有完整回放的 28 局里算。'));
assert.ok(told('heroes', { sum: { deepSampleMatches: 0 } }).includes('这些对局都没有完整的回放，所以没有伤害、轮数、转账、步数和被击倒等对局细节数字。'));
assert.ok(told('hero', { hero: hero(1, '甲', 50, { deepSamples: 12, liveSamples: 3 }) }).includes('除了结算时的星币、攻击力、防御力和生命值上限，上面的平均数只在有完整回放的 28 局里算，这个角色在里面出场 12 次。'));
assert.ok(told('hero', { hero: hero(1, '甲', 50, { deepSamples: 12, liveSamples: 3 }) }).includes('攻击力、防御力和生命值上限，只在看到过的 5 个正在进行的房间里算，见过这个角色 3 次。'));
assert.ok(told('hero', { hero: hero(1, '甲', 50, { deepSamples: 12, liveSamples: 3 }) }).includes('生涯局数是收录到的玩家生涯里的总数，不受上面的条件影响。'));
assert.ok(told('hero', { sum: { modeBreakdown: { coop: 100, pvp: 5, other: 0 } }, wire: { mode: 'all' }, hero: hero(1, '甲', 50) }).some((note) => note.includes('全部模式')));
assert.ok(told('synergy').includes('按局数排时，列出一起打得最多的 16 对；按胜率排时，列出胜率最高的 16 对，局数太少的不算。'));
assert.ok(told('synergy', { wire: { mode: 'pvp' } }).includes('只列出一起打得最多的 16 对。'), '玩家对战里不按胜率排');
assert.ok(told('synergy', { pairs: pairs }).includes('一起打得太少的组合没有列出来。'));
assert.ok(!told('overview', { sum: { difficultySummary: [] } }).join('').includes('平均轮数'), '没有那张表，不用说表里的数怎么算');
assert.match(f.madeAt('2026-12-25T04:39:00Z', true), /^12 月 2[456] 日 \d{1,2}:\d9$/u);
assert.match(f.madeAt('2026-12-25T04:39:00Z', false), /^Dec 2[456], \d{1,2}:\d9$/u);
assert.match(f.madeAt('2026-12-25T04:05:00Z', true), /:[03]5$/u, '几点零几分，要写两位');
assert.equal(f.madeAt('', true), '');
assert.equal(f.averageOf(sum, 'picks'), null);
assert.deepEqual((['winRate', 'giveUpRate', 'avgDamage'] as const).map((sort) => f.averageOf(sum, sort)), [95, 2, 100]);

/* ---- 没有读到 ---- */
const at0 = 1_800_000_000_000;
assert.deepEqual(troubleOf(new Error('统计查询暂时受限，请在 37 秒后重试。'), at0), { kind: 'limit', until: at0 + 37_000 }, '服务器说了等多久，就等多久');
assert.deepEqual(troubleOf(new Error('统计查询暂时受限，请在 0 秒后重试。'), at0), { kind: 'limit', until: at0 }, '已经可以再试');
for (const error of [new Error('统计查询超时，请稍后再试。'), new Error('HTTP 500'), new Error('统计结果与当前筛选不符，请重新读取。'), 'Failed to fetch', undefined, null]) assert.deepEqual(troubleOf(error, at0), { kind: 'failed', until: 0 }, String(error));

console.log('[OK] 数据统计：地址、数字、排法和说法');
