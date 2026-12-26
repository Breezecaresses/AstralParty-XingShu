/**
 * 我的战绩：UID、几句话、角色和名次、一局的结算（xs/web/stats/me/facts.ts）。
 * node --experimental-strip-types src/test/web_me.test.ts
 */
import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { personalStats, type StatsMatch } from '../shared/personalStats.ts';
import { calendarDay, type ProfileMatch } from '../shared/playerProfile.ts';
import type { ReplaySummaryReport } from '../shared/webCloudClient.ts';
import { sumOf } from '../xs/web/account/record/facts.ts';
import {
  cellsOf, columnsOf, groupSaid, isFresh, lastOf, leadOf, missOf, nickOf, placeSaid, rankOf, ranksOf, readUid, seated, seatOf, settleSaid, settleTitle, sharesOf, STATS, syncedSaid, titleOf, troubleOf, type Seen, type Settled,
} from '../xs/web/stats/me/facts.ts';

/* 模式编号照游戏里的：1 标准模式（个人对战），4 合作挑战，11 幸运星争夺战（组队）。 */
const FFA = 1;
const COOP = 4;
const TEAM = 11;
assert.ok([FFA, COOP, TEAM].every((id) => gameCatalog.modes.some((mode) => mode.id === id)), '模式编号变了，下面的例子要跟着换');

/* -- UID -- */
assert.deepEqual(readUid(null), { uid: '', bad: false });
assert.deepEqual(readUid('   '), { uid: '', bad: false });
assert.deepEqual(readUid(' 1008 6421 '), { uid: '10086421', bad: false }, '复制来的常带着空格');
assert.deepEqual(readUid('００1２３'), { uid: '123', bad: false }, '中文输入法打出来的全角数字');
assert.deepEqual(readUid('123456789012345678'), { uid: '123456789012345678', bad: false });
for (const text of ['12a', '1234567890123456789', '-5', '1.5', '0', '0000']) assert.deepEqual(readUid(text), { uid: '', bad: true }, text);

/* -- 没有查到 -- */
const now = 1_000_000;
assert.deepEqual(troubleOf(new Error('upstream code 10013'), now), { why: 'missing', until: 0 });
assert.equal(troubleOf(new Error('upstream code 100134'), now).why, 'failed');
assert.deepEqual(troubleOf(Object.assign(new Error('查询过于频繁（HTTP 429），请稍后再试'), { until: now + 40_000 }), now), { why: 'limit', until: now + 40_000 });
assert.deepEqual(troubleOf(Object.assign(new Error('HTTP 429'), { until: now - 1, retryAt: now + 9_000 }), now), { why: 'limit', until: now + 9_000 });
assert.deepEqual(troubleOf(new Error('HTTP 429'), now), { why: 'limit', until: now + 15_000 }, '没有说要等多久的，等 15 秒');
assert.equal(troubleOf(new TypeError('Failed to fetch'), now).why, 'network');
assert.equal(troubleOf(new Error('无法连接星枢云端，请检查网络后重试。'), now).why, 'network');
assert.equal(troubleOf(new DOMException('Request cancelled', 'AbortError'), now).why, 'network', '等得太久');
assert.equal(troubleOf(new Error('PROFILE_ID_MISMATCH'), now).why, 'failed');
assert.equal(troubleOf('一句话', now).why, 'failed');
assert.equal(missOf(new Error('下载回放失败（HTTP 404）'), now).why, 'gone');
assert.equal(missOf(new Error('无法连接星枢云端，请检查网络后重试。'), now).why, 'network');
assert.deepEqual(missOf(Object.assign(new Error('回放查询暂时受限，请在 8 秒后重试。'), { retryAt: now + 8_000 }), now), { why: 'limit', until: now + 8_000 });
assert.equal(missOf(new Error('正在解析其他回放，请稍后再试。'), now).why, 'busy');
assert.equal(missOf(new Error('回放解析超时，请稍后再试。'), now).why, 'slow');
assert.equal(missOf(new TypeError('Load failed'), now).why, 'network');
assert.equal(missOf(new Error('返回的对局与请求不匹配，请重新选择回放。'), now).why, 'failed');

/* -- 自己同步过的 -- */
const minutes = (n: number) => now - n * 60_000;
const kept = (time: number) => [{ time } as ProfileMatch];
assert.equal(isFresh({ observedAt: minutes(4), records: [] }, now), true, '刚同步过');
assert.equal(isFresh({ observedAt: minutes(6), records: kept(minutes(90)) }, now), false);
assert.equal(isFresh({ observedAt: minutes(6), records: kept(minutes(1)) }, now), true, '最近一局刚打完');
assert.equal(isFresh({ observedAt: undefined, records: [] }, now), false);
assert.equal(isFresh({ observedAt: now + 9, records: [] }, now), true, '页面开着的时候才同步的');
const noon = (date: string) => new Date(`${date}T12:00:00`).getTime();
const today = calendarDay(new Date(noon('2026-12-25')));
assert.equal(syncedSaid(noon('2026-12-03'), today, true), '没有读到公开的最近几局，这里是 12 月 3 日同步的。');
assert.equal(syncedSaid(noon('2026-12-24'), today, true), '没有读到公开的最近几局，这里是昨天同步的。');
assert.equal(syncedSaid(noon('2026-12-25'), today, false), 'Your public matches did not load. This was synced today.');
assert.equal(syncedSaid(noon('2025-12-03'), today, false), 'Your public matches did not load. This was synced on Dec 3, 2025.');
assert.equal(syncedSaid(undefined, today, true), '没有读到公开的最近几局，这里是上次同步的。');

/* -- 大标题和下面的一段 -- */
const row = (rank: number, mapId = COOP, heroId = 129, i = 0): StatsMatch => ({ time: 2_000_000 - i * 1000, rank, heroId, mapId });
/** 从新到旧，1 是赢，0 是输，- 是不算输赢的组队局。 */
const rows = (text: string) => [...text].map((one, i) => (one === '-' ? row(0, TEAM, 129, i) : row(one === '1' ? 1 : 2, COOP, 129, i)));
const see = (records: StatsMatch[], more: Partial<Seen> & { career?: { matches: number; wins: number } } = {}): Seen => ({
  name: '小白', self: false, few: true, ...more,
  sum: sumOf({ records, career: more.career }), stats: personalStats(records, gameCatalog.modes, 10), last: lastOf(records),
});
const usual = { matches: 8104, wins: 7423 };

assert.deepEqual(titleOf(see(rows('1101011011'), { career: usual }), true), ['小白，', '赢了 7,423 局。']);
assert.deepEqual(titleOf(see(rows('1101011011'), { career: usual }), false), ['小白', 'won 7,423 of 8,104 matches.']);
assert.deepEqual(titleOf(see(rows('1101011011')), true), ['小白，', '最近 10 局赢了 7 局。']);
assert.deepEqual(titleOf(see([...rows('110'), row(0, TEAM, 129, 9)]), true), ['小白，', '最近分出输赢的 3 局赢了 2 局。'], '没有名次的不算在里面');
assert.deepEqual(titleOf(see(rows('00')), true), ['小白，', '最近打了 2 局。']);
assert.deepEqual(titleOf(see(rows('0')), false), ['小白', 'recently played 1 match.']);
assert.deepEqual(titleOf(see([], { career: { matches: 12, wins: 0 } }), true), ['小白，', '打了 12 局。']);
assert.deepEqual(titleOf(see([]), true), ['小白，', '最近没有对局。']);
assert.deepEqual(titleOf(see([], { self: true }), true), ['你最近', '没有对局。']);
assert.deepEqual(titleOf(see(rows('1101'), { self: true }), true), ['最近的 4 局里，', '你赢了 3 局。']);
assert.deepEqual(titleOf(see(rows('1101'), { self: true, few: false, career: usual }), true), ['吉星派对里，', '你赢了 7,423 局。']);

assert.equal(leadOf(see(rows('0011011011'), { career: usual, level: 58 }), true), '58 级，一共打了 8,104 局。最近 10 局赢了 6 局，胜率比平时低 32 个百分点，目前 2 连败。');
assert.equal(leadOf(see(rows('1101111111'), { career: { matches: 100, wins: 60 } }), true), '一共打了 100 局。最近 10 局赢了 9 局，胜率比平时高 30 个百分点，目前 2 连胜。');
assert.equal(leadOf(see(rows('1011111111'), { career: { matches: 1000, wins: 903 } }), true), '一共打了 1,000 局。最近 10 局赢了 9 局，胜率和平时差不多。');
assert.equal(leadOf(see(rows('1111111111'), { career: usual }), true), '一共打了 8,104 局。最近 10 局全赢了，胜率比平时高 8 个百分点。', '全赢了就不再说几连胜');
assert.equal(leadOf(see(rows('0000'), { career: usual }), true), '一共打了 8,104 局。最近 4 局都没有赢。', '不到 5 局不和平时比');
assert.equal(leadOf(see(rows('1101011011'), { level: 58 }), true), '58 级。目前 2 连胜。', '标题里写过最近几局赢了几局');
assert.equal(leadOf(see(rows('1111')), true), '', '标题里写了 4 局赢了 4 局');
assert.equal(leadOf(see(rows('00'), { career: { matches: 50, wins: 0 } }), true), '最近 2 局都没有赢。', '标题里写过打了几局');
assert.equal(leadOf(see(rows('1'), { career: usual }), true), '一共打了 8,104 局。最近一局赢了。');
assert.equal(leadOf(see(rows('0'), { career: usual }), false), 'Lost the latest match.', '英文标题里写过一共几局');
assert.equal(leadOf(see(rows('1'.repeat(12)), { career: usual }), true), '一共打了 8,104 局。最近 10 局全赢了，胜率比平时高 8 个百分点。', '只知道最近几局的，说不准连着赢了几局');
assert.equal(leadOf(see(rows('01010'), { self: true, few: false }), true), '最近 5 局赢了 2 局。', '没有连着赢过，不写“最长 1 连胜”');
assert.equal(leadOf(see([row(0, TEAM)], { level: 3 }), true), '3 级。最近一局不算输赢。', '标题只写打了几局');
assert.equal(leadOf(see(rows('---'), { career: usual }), true), '一共打了 8,104 局。最近 3 局都不算输赢。');
assert.equal(leadOf(see(rows('---'), { career: usual }), false), 'The last 3 matches count as neither wins nor losses.');
assert.deepEqual(lastOf(rows('10-1')), [true, false, null, true]);
assert.equal(lastOf(rows('1'.repeat(12))).length, 10);
assert.equal(leadOf(see(rows('1101-11110110'), { career: usual }), true), '一共打了 8,104 局。最近 10 局里有 9 局分出输赢，赢了 7 局，胜率比平时低 14 个百分点，目前 2 连胜。', '说的是下面列着的那十局，不往前面去凑');
assert.equal(leadOf(see(rows('-1111110110'), { career: usual }), true), '一共打了 8,104 局。最近 10 局里有 9 局分出输赢，赢了 8 局，胜率比平时低 3 个百分点。', '最新的一局不算输赢，连胜就断了');
assert.equal(leadOf(see(rows('---------0'), { career: usual }), true), '一共打了 8,104 局。最近 10 局里只有 1 局分出输赢，输了。');
assert.equal(leadOf(see(rows('--11'), { career: usual }), true), '一共打了 8,104 局。最近 4 局里有 2 局分出输赢，全赢了。');
assert.equal(leadOf(see(rows('--00'), { career: usual }), false), 'Of the last 4, 2 had a result and none were won.');
assert.equal(leadOf(see(rows('-'.repeat(10) + '1110'), { self: true, few: false, career: usual }), true), '一共打了 8,104 局。最近 10 局都不算输赢。最长 3 连胜。');
assert.equal(leadOf(see(rows('-'.repeat(10) + '1110'), { self: true, few: false, career: usual }), false), '8,104 matches in all. The last 10 matches count as neither wins nor losses. 3 in a row at best.');
assert.equal(leadOf(see(rows('1111111110'), { career: { matches: 1000, wins: 890 } }), false), 'Won 9 of the last 10, 1 point above the usual win rate, 9 wins in a row right now.');
assert.equal(leadOf(see([], { career: usual }), true), '一共打了 8,104 局。没有读到最近的对局。');
assert.equal(leadOf(see([], { level: 3 }), true), '3 级。');
const many = rows('11' + '0' + '1111' + '0'.repeat(23));
assert.equal(leadOf(see(many, { self: true, few: false }), true), '最近 10 局赢了 6 局，胜率比平时高 40 个百分点，目前 2 连胜，最长 4 连胜。');
assert.equal(leadOf(see(many.slice(0, 29), { self: true, few: false }), true), '最近 10 局赢了 6 局，目前 2 连胜，最长 4 连胜。', '一共不到 30 局，说不上“平时”');
assert.equal(leadOf(see(rows('11111'), { career: { matches: 6, wins: 5 } }), true), '一共打了 6 局。最近 5 局全赢了。');
assert.equal(leadOf(see(rows('1'.repeat(12) + '0'), { self: true, few: false }), true), '最近 10 局全赢了，目前 12 连胜。', '看得到全部对局的，说得出一共几连胜；它就是最长的');
assert.equal(leadOf(see(rows('0011011011'), { career: usual, level: 58 }), false), 'Level 58. Won 6 of the last 10, 32 points below the usual win rate, 2 losses in a row right now.');
for (const zh of [true, false]) for (const records of [[], rows('1'), rows('0'), rows('10'), rows('-'), rows('-1'), rows('1--0'), rows('11-111-111--1'), many]) for (const career of [undefined, usual, { matches: 3, wins: 0 }]) for (const self of [true, false]) for (const few of [true, false]) {
  const one = see(records, { career, self, few, level: 7 });
  const said = [...titleOf(one, zh), leadOf(one, zh)].join('|');
  assert.ok(!/undefined|NaN|null|，。|。。|, \.|  /u.test(said), said);
}

/* -- 角色、名次 -- */
assert.equal(groupSaid({ decided: 0, wins: 0 }, true), '不算输赢');
assert.equal(groupSaid({ decided: 4, wins: 3 }, true), '赢了 3 局', '不到 5 局不写胜率');
assert.equal(groupSaid({ decided: 5, wins: 3 }, true), '胜率 60%');
assert.equal(placeSaid(null, true), '');
assert.equal(placeSaid(7 / 3, true), '平均第 2.33 名');
assert.deepEqual(cellsOf({ matches: 3, wins: 2, decided: 3 }, 1), [{ won: 100, known: 100, all: 100 }, { won: 100, known: 100, all: 100 }, { won: 0, known: 100, all: 100 }]);
assert.deepEqual(cellsOf({ matches: 4, wins: 1, decided: 2 }, 1).map(({ won, known }) => `${won}/${known}`), ['100/100', '0/100', '0/0', '0/0'], '赢的、没赢的、不算输赢的分开');
assert.deepEqual(cellsOf({ matches: 25, wins: 13, decided: 25 }, 10), [{ won: 100, known: 100, all: 100 }, { won: 30, known: 100, all: 100 }, { won: 0, known: 50, all: 50 }]);
assert.deepEqual(cellsOf({ matches: 25, wins: 13, decided: 22 }, 10)[2], { won: 0, known: 20, all: 50 });
assert.equal(cellsOf({ matches: 100, wins: 1, decided: 100 }, 10).length, 10);
assert.equal(cellsOf({ matches: 101, wins: 1, decided: 101 }, 20).length, 5, '零头太小的不画');
assert.deepEqual(cellsOf({ matches: 1, wins: 1, decided: 1 }, 200), [{ won: 1, known: 7, all: 7 }], '再少也看得见有一点；分出输赢的不会画成空心的');
assert.deepEqual(ranksOf({}), []);
assert.deepEqual(ranksOf({ 1: 3, 3: 1 }), [{ rank: 1, n: 3, share: 75 }, { rank: 2, n: 0, share: 0 }, { rank: 3, n: 1, share: 25 }, { rank: 4, n: 0, share: 0 }]);
assert.equal(ranksOf({ 6: 1 }).length, 6);
assert.equal(ranksOf({ 12: 1 }).length, 8, '再多的人也只列前八名');

/* -- 一局的结算 -- */
const seat = (slot: number, more: Partial<Settled> = {}) => ({ id: `seat-${slot}`, pid: 80000 + slot, slot, label: `P${slot}`, nick: `玩家${slot}`, heroId: 100 + slot, heroName: '某人', relics: [], ...more }) as unknown as Settled;
const report = (modeId: number, players: Settled[], meta: Record<string, unknown> = {}) => ({
  replayId: '1797253652230683', server: 'cn', players,
  meta: { mapId: 82016, mapName: '异变图书馆', difficultyName: '疯狂', modeId, rounds: 12, durationSec: 1460, win: true, roomMode: '', ...meta },
}) as unknown as ReplaySummaryReport;
const four = [1, 2, 3, 4].map((slot) => seat(slot));

assert.equal(settleTitle(report(COOP, four), true), '疯狂难度的异变图书馆，通关了。');
assert.equal(settleTitle(report(COOP, four, { win: 0, difficultyName: '噩梦难度', mapName: '星趴·梦想号' }), true), '噩梦难度的梦想号，没有通关。');
assert.equal(settleTitle(report(COOP, four, { win: undefined, difficultyName: '' }), true), '异变图书馆。');
assert.equal(settleTitle(report(COOP, four, { mapName: '' }), true), '疯狂难度的这张地图，通关了。');
assert.equal(settleTitle(report(COOP, four), false), '异变图书馆, Insane: cleared.');
const duel = [seat(1, { rank: 3 }), seat(2, { rank: 1, nick: '[color=#ff0]阿照[/color]' }), seat(3, { rank: 2 }), seat(4, { rank: 4 })];
assert.equal(settleTitle(report(FFA, duel, { difficultyName: '', mapName: '十字路口站' }), true), '十字路口站，阿照拿了第一名。');
assert.deepEqual(seated(report(FFA, duel)).map(({ slot }) => slot), [2, 3, 1, 4], '个人对战照名次排');
assert.deepEqual(seated(report(COOP, [...duel].reverse())).map(({ slot }) => slot), [1, 2, 3, 4], '别的照号位排');
assert.equal(rankOf(report(FFA, duel), duel[0]), 3);
assert.equal(rankOf(report(COOP, duel), duel[0]), undefined);
assert.equal(rankOf(report(FFA, [seat(1, { rank: 1 }), seat(2, { rank: 1 })]), seat(1, { rank: 1 })), undefined, '两个人都写着第一名的不算');
assert.equal(settleTitle(report(FFA, [seat(1, { rank: 1 }), seat(2, { rank: 1 })], { difficultyName: '' }), true), '异变图书馆。');
assert.equal(settleTitle(report(TEAM, duel, { difficultyName: '' }), true), '异变图书馆。', '组队的没有个人名次');
assert.equal(rankOf(report(FFA, [seat(1, { rank: 1 }), { ...seat(2, { rank: 2 }), id: 'seat-1' }]), seat(1, { rank: 1 })), undefined, '人对不上的，名次也说不准');
assert.equal(nickOf({ nick: '', label: 'P2' }, true), '2 号位的玩家');
assert.equal(nickOf({ nick: '', label: '角色1' }, false), 'Unnamed player', '号位说不准的不写');
assert.deepEqual(['P1', ' P4 ', 'P0', '角色1', ''].map((label) => seatOf({ label })), [1, 4, 0, 0, 0]);

assert.equal(settleSaid(report(COOP, four), true), '打了 12 轮，用了 24 分 20 秒。');
assert.equal(settleSaid(report(COOP, four, { durationSec: 1200 }), true), '打了 12 轮，用了 20 分钟。');
assert.equal(settleSaid(report(COOP, four, { durationSec: 40, rounds: 0 }), true), '用了 40 秒。');
assert.equal(settleSaid(report(COOP, four, { durationSec: Number.NaN, rounds: 0 }), true), '');
assert.equal(settleSaid(report(COOP, four, { durationSec: -5 }), true), '打了 12 轮。');
assert.equal(settleSaid(report(COOP, four, { rounds: 1 }), false), '1 round, 24 min 20 s.');

const hit = [90, 30, 0, 0].map((totalDamage, i) => seat(i + 1, { totalDamage }));
assert.deepEqual(sharesOf(hit, 'totalDamage'), [{ value: 90, share: 75 }, { value: 30, share: 25 }, { value: 0, share: 0 }, { value: 0, share: 0 }]);
assert.deepEqual(sharesOf([seat(1, { totalDie: 0 }), seat(2, { totalDie: 0 })], 'totalDie')?.map(({ share }) => share), [0, 0], '都是 0 的不除以 0');
assert.deepEqual(sharesOf([seat(1, { stars: 2 }), seat(2)], 'stars'), [{ value: 2, share: 100 }, { value: null, share: 0 }], '缺一个人的，照实写没有');
assert.deepEqual(sharesOf([seat(1, { stars: Number.NaN }), seat(2, { stars: 3 })], 'stars'), [{ value: null, share: 0 }, { value: 3, share: 100 }], '不是数的当作没有');
assert.equal(sharesOf(four, 'battleDiceSixCount'), null, '早先的回放没有记录的，整项不写');
const moved = [1, 2, 3, 4].map((slot) => seat(slot, { totalDamage: 9, transferOut: 0, transferIn: 0 }));
const keys = (modeId: number, players: Settled[]) => columnsOf(report(modeId, players)).map(({ key }) => key).join();
assert.equal(keys(FFA, moved), 'totalDamage', '个人对战没有转账，两列都是 0 的不列');
assert.equal(keys(COOP, moved), 'totalDamage,transferOut,transferIn', '合作局里谁都没有转，也是一回事');
assert.equal(keys(TEAM, [seat(1, { transferOut: 5, transferIn: 0 }), seat(2, { transferOut: 0, transferIn: 5 })]), 'transferOut,transferIn', '真的转过的都列');
assert.equal(new Set(STATS.map(({ key }) => key)).size, STATS.length);
assert.ok(STATS.every(({ zh }) => !/造成伤害|死亡|金币/u.test(zh)), '照游戏里的叫法写');

console.log('[OK] 我的战绩：UID、几句话、角色和名次、一局的结算');
