/**
 * 战绩主页和名片上的数字、日期、说法（xs/web/account/record/facts.ts）。
 * node --experimental-strip-types src/test/web_record.test.ts
 */
import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { calendarDay, calendarRange, DAY_MS, profilePeriod, type ProfileMatch } from '../shared/playerProfile.ts';
import { createCard, decodeCard, shareableCardHash, type ProfileCard } from '../shared/profileCard.ts';
import {
  askOf, cardLead, cardLines, cardUntil, columnsOf, dateOf, dayTold, fewRange, headline, leadIn, leadOf, levelOf, monthsOf, percent, rateOf, resultOf, spanOf, stepFrom, sumOf, weekOf, weeksOf, whenOf, yearOf, yearTold,
} from '../xs/web/account/record/facts.ts';
import { unitOf } from '../xs/web/unit.ts';

const day = (y: number, m: number, d: number) => Date.UTC(y, m - 1, d) / DAY_MS;
const at = (y: number, m: number, d: number, h = 20, min = 5) => new Date(y, m - 1, d, h, min).getTime();
const today = day(2026, 12, 24);
const plain = (text: string) => text.replace(/\u00a0/gu, ' ');

/* 模式编号照游戏里的：1 标准模式（个人对战），4 合作挑战，8 玩家对战练习。 */
const FFA = 1;
const COOP = 4;
const PRACTICE = 8;
assert.ok([FFA, COOP, PRACTICE].every((id) => gameCatalog.modes.some((mode) => mode.id === id)), '模式编号变了，下面的例子要跟着换');

/* -- 胜率 -- */
assert.equal(rateOf(0, 0), 0);
assert.equal(rateOf(7423, 8104), 91.6);
assert.equal(rateOf(9999, 10000), 99.9, '输过的不写 100%');
assert.equal(rateOf(1, 9999), 0.1, '赢过的不写 0%');
assert.equal(rateOf(5, 5), 100);
assert.equal(percent(1, 2), '50%');
assert.equal(percent(7423, 8104), '91.6%');

/* -- 日期 -- */
assert.equal(dateOf(today, today, true), '12 月 24 日');
assert.equal(dateOf(today, today, true, true), '今天');
assert.equal(dateOf(today - 1, today, true, true), '昨天');
assert.equal(dateOf(day(2025, 12, 31), today, true, true), '2025 年 12 月 31 日');
assert.equal(dateOf(day(2025, 12, 31), today, false), 'Dec 31, 2025');
assert.equal(dateOf(day(2026, 3, 1), today, false), 'Mar 1');
assert.equal(weekOf(today, true), '星期四');
assert.equal(weekOf(today, false), 'Thursday');
assert.equal(whenOf(at(2026, 12, 24, 9, 5), today, true), '今天 9:05');
assert.equal(whenOf(at(2026, 12, 24, 0, 0), today, false), 'Today 0:00');
assert.equal(whenOf(at(2026, 12, 3), today, true), '12 月 3 日 20:05');
assert.equal(spanOf(day(2025, 1, 1), day(2025, 12, 31), true), '2025 年');
assert.equal(spanOf(day(2026, 1, 1), today, true), '2026 年 1 月 1 日至 12 月 24 日');
assert.equal(spanOf(day(2025, 12, 25), today, true), '2025 年 12 月 25 日至 2026 年 12 月 24 日');
assert.equal(spanOf(day(2025, 12, 25), today, false), 'Dec 25, 2025 – Dec 24, 2026');
assert.equal(spanOf(day(2026, 1, 1), today, false), 'Jan 1 – Dec 24, 2026');
assert.equal(spanOf(today, today, true), '2026 年 12 月 24 日');

/* -- 一局的结果 -- */
const told = (rank: number, mapId: number, zh = true) => resultOf({ rank, mapId }, zh);
assert.deepEqual(told(1, FFA), { won: true, known: true, mark: '第 1 名', said: '拿了第一名' });
assert.deepEqual(told(3, FFA), { won: false, known: true, mark: '第 3 名', said: '第 3 名' });
assert.equal(told(1, FFA, false).said, 'finished first');
assert.equal(told(3, FFA, false).mark, '#3');
assert.equal(told(1, COOP).said, '赢了');
assert.equal(told(1, COOP).mark, '胜');
assert.equal(told(2, COOP).won, false);
assert.equal(told(2, COOP).mark, '负');
assert.equal(told(1, PRACTICE).known, false, '练习局不算输赢');
assert.ok(!told(1, PRACTICE).won);
assert.ok(told(1, PRACTICE).said.endsWith('没有个人名次'), told(1, PRACTICE).said);
assert.ok(told(1, PRACTICE, false).said.endsWith('has no personal rank'), told(1, PRACTICE, false).said);
for (const zh of [true, false]) {
  const { short, note, said } = told(1, PRACTICE, zh);
  assert.ok(short && note, '写大字的地方拆成两段');
  assert.equal(said, zh ? `${short}${note}` : `${short} has ${note}`, '拆开的两段接起来就是整句');
}
assert.equal(told(1, FFA).short, undefined, '有名次的本来就短，不拆');
assert.equal(told(0, FFA).known, false);
assert.equal(told(0, FFA).said, '结果未知');

/* -- 最上面那一句 -- */
const row = (time: number, rank = 1, mapId = COOP, heroId = 1): ProfileMatch => ({ time, heroId, mapId, rank });
const some = [row(at(2026, 12, 24)), row(at(2026, 12, 23), 2), row(at(2026, 12, 23, 10), 1, PRACTICE)];
const kept = sumOf({ records: some });
assert.deepEqual(kept, { from: 'kept', matches: 3, wins: 1, decided: 2 });
assert.deepEqual(headline(kept, true), ['分出输赢的 2 局里，', '你赢了 1 局。'], '标题里的局数和旁边的胜率是同一个分母');
assert.deepEqual(headline(kept, false), ['Of 2 matches with a result,', 'you won 1 match.']);
const clear = { from: 'kept', matches: 8, wins: 5, decided: 8 } as const;
assert.deepEqual(headline(clear, true), ['收录的 8 局里，', '你赢了 5 局。']);
assert.deepEqual(headline(clear, false), ['Of 8 matches on file,', 'you won 5 matches.']);
assert.deepEqual(headline({ ...clear, matches: 1, wins: 1, decided: 1 }, false), ['Of 1 match on file,', 'you won 1 match.']);
/* 只读到公开的最近几局：不说成“收录的”，下面写着星枢还没有收录。 */
assert.deepEqual(headline(clear, true, true), ['最近的 8 局里，', '你赢了 5 局。']);
assert.deepEqual(headline(kept, true, true), ['最近分出输赢的 2 局里，', '你赢了 1 局。']);
assert.deepEqual(headline(kept, false, true), ['Of your last 2 matches with a result,', 'you won 1 match.']);
assert.deepEqual(headline({ ...clear, wins: 0 }, true, true), ['吉星派对里，', '你最近打了 8 局。']);
assert.deepEqual(headline({ ...clear, wins: 0 }, false, true), ['In Astral Party,', 'you recently played 8 matches.']);
/* 只读到常用角色的统计。 */
const nothing = { from: 'kept', matches: 0, wins: 0, decided: 0 } as const;
assert.ok(!headline(nothing, true).join('').includes('0'), '不写“你打了 0 局”');
assert.ok(!headline(nothing, false).join('').includes('0'));
assert.equal(leadOf(nothing, null, null, today, true), '总场次和每一局暂时没有读到。');
const whole = { from: 'career', matches: 8104, wins: 7423, decided: 8104 } as const;
assert.deepEqual(headline(whole, true), ['吉星派对里，', '你赢了 7,423 局。']);
assert.deepEqual(headline(whole, true, true), headline(whole, true), '有生涯总数的，不管读到了几局');
assert.deepEqual(headline({ from: 'career', matches: 300, wins: 0, decided: 300 }, true, true), ['吉星派对里，', '你打了 300 局。'], '有生涯总数的不写“最近”');
assert.deepEqual(headline({ ...whole, wins: 0, matches: 3, decided: 3 }, true), ['吉星派对里，', '你打了 3 局。'], '一局没赢的不写“赢了 0 局”');
assert.deepEqual(headline({ from: 'kept', matches: 8, wins: 0, decided: 0 }, false), ['In Astral Party,', 'you played 8 matches.']);
const lately = { total: 994, active: 215, best: 32 };
assert.equal(leadOf(whole, lately, today, today, true), '一共打了 8,104 局。最近一年有 215 天在打，最长连胜 32 局。');
assert.equal(leadOf(whole, null, null, today, true), '一共打了 8,104 局。');
assert.equal(leadOf(whole, { ...lately, best: 1 }, today, today, true), '一共打了 8,104 局。最近一年有 215 天在打。', '连胜一局不算连胜');
assert.equal(leadOf(whole, { total: 0, active: 0, best: 0 }, day(2025, 4, 13), today, true), '一共打了 8,104 局。最近一局在 2025 年 4 月 13 日。');
assert.equal(leadOf(kept, { total: 3, active: 2, best: 1 }, today, today, true), '一共收录了 3 局。最近一年有 2 天在打。', '标题只数了分得出输赢的，全部有几局在这里交代');
assert.equal(leadOf(clear, { total: 8, active: 2, best: 1 }, today, today, true), '最近一年有 2 天在打。', '标题里已经写了几局，不再写一遍');
assert.equal(leadOf(kept, null, null, today, true, true), '另外 1 局没有个人名次。');
assert.equal(leadOf(kept, null, null, today, false, true), '1 more has no personal rank.');
assert.equal(leadOf(clear, null, null, today, true, true), '');
assert.equal(leadOf({ ...kept, wins: 0 }, { total: 3, active: 2, best: 0 }, today, today, true), '最近一年有 2 天在打。', '一局没赢的，标题写的就是全部局数');
assert.ok(leadOf({ from: 'kept', matches: 8, wins: 0, decided: 0 }, null, null, today, true).includes('算不出胜率'));
assert.equal(leadOf(whole, { total: 1, active: 1, best: 0 }, today, today, false), '8,104 matches in all. Played on 1 day in the last year.');

/* 真的生涯统计。 */
assert.deepEqual(sumOf({ records: some, career: { matches: 8104, wins: 7423 } }), whole);
assert.equal(sumOf({ records: some, career: { matches: 3, wins: 2 } }).from, 'career');
assert.deepEqual(sumOf({ records: some, career: { matches: 2, wins: 2 } }), kept, '生涯总数比收录的还少，是旧的，数收录的');

/* -- 日历 -- */
assert.deepEqual([0, 1, 2, 3, 5, 6, 9, 10, 99].map(levelOf), [0, 1, 1, 2, 2, 3, 3, 4, 4]);
assert.equal(leadIn(day(2026, 12, 21)), 0, '星期一在最上面');
assert.equal(leadIn(day(2026, 12, 27)), 6, '星期日在最下面');
for (const now of [today, day(2026, 1, 1), day(2024, 2, 29), day(2028, 12, 31)]) {
  const { start, end } = calendarRange(now);
  const days = end - start + 1;
  assert.equal(days, 365);
  assert.ok(weeksOf(start, days) === 53, `${weeksOf(start, days)} 列`);
  const months = monthsOf(start, days);
  assert.ok(months.length >= 11 && months.length <= 13, `${months.length} 个月份名`);
  months.forEach(({ col, month }, i) => {
    assert.ok(i === 0 || col - months[i - 1].col >= 3, '两个月份名叠在一起了');
    assert.ok(col < columnsOf(start, days) - 1, '最后一列写不下月份名');
    // 这一列里真的有这个月的日子。
    const inside = Array.from({ length: 7 }, (_, k) => start - leadIn(start) + col * 7 + k).filter((one) => one >= start && one <= end);
    assert.ok(inside.some((one) => new Date(one * DAY_MS).getUTCMonth() === month), '月份名写错了列');
  });
}
{
  const { start, end } = calendarRange(today, 2024);
  assert.equal(end - start + 1, 366);
  assert.ok(weeksOf(start, 366) <= 54);
}
/* 看今年：右边还空着，这个月的名字从 1 号起就写得下。 */
for (const [y, m, d] of [[2026, 12, 1], [2026, 12, 24], [2027, 1, 1], [2027, 2, 1], [2028, 2, 29]]) {
  const { start, end } = calendarRange(day(y, m, d), y);
  assert.equal(start, day(y, 1, 1));
  assert.equal(columnsOf(start, end - start + 1), 53);
  assert.deepEqual(monthsOf(start, end - start + 1).map(({ month }) => month), Array.from({ length: m }, (_, i) => i), `${y} 年 ${m} 月 ${d} 日`);
}
assert.deepEqual(monthsOf(day(2026, 3, 5), 200)[0], { col: 0, month: 2 }, '从月初几号开始的，第一列写得下这个月');
assert.deepEqual(monthsOf(day(2026, 3, 8), 200)[0].month, 3, '月初那几天已经过了的，从下个月写起');

assert.deepEqual(yearOf(some, undefined, today), { year: undefined, years: [2026], gone: false });
const old = [row(at(2025, 4, 13)), row(at(2024, 6, 1))];
assert.deepEqual(yearOf(old, undefined, today), { year: 2025, years: [2025, 2024], gone: false }, '最近一年没有对局，看最后打过的那一年');
assert.equal(yearOf(old, null, today).year, undefined, '自己选了“最近一年”的不改');
assert.equal(yearOf(old, 2024, today).year, 2024);
assert.deepEqual(yearOf(old, 2020, today), { year: 2025, years: [2025, 2024], gone: true }, '选过的年份没有了');
assert.deepEqual(yearOf([], undefined, today), { year: undefined, years: [], gone: false });
assert.equal(yearOf([row(at(2025, 12, 25))], undefined, today).year, undefined, '正好一年前的还算最近一年');
assert.equal(yearOf([row(at(2025, 12, 24))], undefined, today).year, 2025);

/* 日历下面的一句。 */
assert.equal(yearTold({ wins: 910, decided: 990, longestWinStreak: 32 }, false, true), '赢了 910 局，胜率 91.9%，最长连胜 32 局。');
assert.equal(yearTold({ wins: 910, decided: 990, longestWinStreak: 32 }, true, true), '赢了 910 局，胜率 91.9%。', '最近一年的连胜，大标题下面写过了');
assert.equal(yearTold({ wins: 1, decided: 4, longestWinStreak: 1 }, false, false), '1 won, 25%.');
assert.equal(yearTold({ wins: 0, decided: 4, longestWinStreak: 0 }, false, true), '', '一局没赢的不写“赢了 0 局”');
assert.equal(yearTold({ wins: 0, decided: 0, longestWinStreak: 0 }, false, true), '');

/* 只读到公开的几局时，名片说的是哪段时间。 */
assert.deepEqual(fewRange(some, today), { start: today - 1, end: today });
assert.deepEqual(fewRange([row(at(2026, 12, 1)), row(at(2025, 12, 25))], today), { start: day(2025, 12, 25), end: today }, '正好一年前的还说到今天');
assert.deepEqual(fewRange([row(at(2025, 4, 13)), row(at(2025, 4, 1))], today), { start: day(2025, 4, 1), end: day(2025, 4, 13) }, '很久没打的，说到最近一局为止');
assert.deepEqual(fewRange([row(at(2026, 12, 1)), row(at(2024, 1, 1))], today), { start: day(2026, 12, 1) - 364, end: day(2026, 12, 1) }, '隔得太久的，名片最多装得下一年');
assert.deepEqual(fewRange([], today), { start: today, end: today });

const on = [100, 103, 107, 114, 115, 130];
assert.equal(stepFrom(107, 'ArrowDown', on), 114);
assert.equal(stepFrom(107, 'ArrowUp', on), 103);
assert.equal(stepFrom(107, 'ArrowRight', on), 114, '右边一个星期');
assert.equal(stepFrom(114, 'ArrowLeft', on), 107);
assert.equal(stepFrom(100, 'ArrowRight', on), 107, '中间隔着的一天跳过去');
assert.equal(stepFrom(107, 'ArrowLeft', on), 100);
assert.equal(stepFrom(115, 'ArrowRight', on), 130, '下个星期没有打，去最近的一天');
assert.equal(stepFrom(130, 'ArrowRight', on), undefined);
assert.equal(stepFrom(107, 'Home', on), 100);
assert.equal(stepFrom(107, 'End', on), 130);
assert.equal(stepFrom(107, 'a', on), undefined);

assert.equal(dayTold({ count: 0, wins: 0, decided: 0 }, true), '没有对局');
assert.equal(dayTold({ count: 5, wins: 4, decided: 5 }, true), '打了 5 局，赢了 4 局');
assert.equal(dayTold({ count: 5, wins: 3, decided: 4 }, true), '打了 5 局，赢了 3 局，有 1 局不算输赢');
assert.equal(dayTold({ count: 2, wins: 0, decided: 0 }, true), '打了 2 局，都不算输赢');
assert.equal(dayTold({ count: 1, wins: 0, decided: 0 }, true), '打了 1 局，不算输赢');
assert.equal(dayTold({ count: 2, wins: 0, decided: 0 }, false), '2 matches, no result');
assert.equal(dayTold({ count: 5 }, true), '打了 5 局', '名片上不知道输赢，就不说');
assert.equal(dayTold({ count: 1, wins: 1, decided: 1 }, false), '1 match, 1 won');
assert.equal(dayTold({ count: 3, wins: 1, decided: 2 }, false), '3 matches, 1 won, 1 with no result');

/* -- 常用角色一格算几局 -- */
for (const most of [14, 26]) {
  for (const top of [1, 5, 14, 15, 26, 27, 60, 131, 994, 2431, 12000, 99999]) {
    const unit = unitOf(top, most);
    assert.ok(top / unit <= most, `${top} 局排成 ${top / unit} 格`);
    assert.ok(/^[125]0*$/u.test(String(unit)), `一格是 ${unit} 局`);
    assert.ok(unit === 1 || top / unit > most / 2.6, `${top} 局只有 ${top / unit} 格，太少了`);
  }
}

/* -- 怎么看到全部 -- */
assert.equal(askOf(false, undefined), 'verify');
assert.equal(askOf(false, 'signed-in'), 'verify', '没有核验的先核验');
assert.equal(askOf(true, 'checking'), null, '还没查清楚的先不说');
assert.equal(askOf(true, undefined), null);
assert.deepEqual((['signed-out', 'signed-in', 'expired', 'mismatch', 'forbidden', 'network', 'limit', 'storage'] as const).map((one) => askOf(true, one)),
  ['signin', 'sync', 'again', 'other', 'denied', 'retry', 'retry', 'storage']);

/* -- 名片 -- */
const base: ProfileCard = { start: today - 364, end: today };
const results = { total: 994, wins: 910, decided: 990, best: 32, form: Array(10).fill('win'), active: 215 };
assert.deepEqual(cardLines({ ...base, game: { nick: '示例玩家' }, career: { matches: 8104, wins: 7423 }, results }, true), ['示例玩家', '赢了 7,423 局。']);
assert.deepEqual(cardLines({ ...base, name: '星枢名', results }, true), ['星枢名', '990 局里赢了 910 局。'], '和旁边的胜率是同一个分母');
assert.deepEqual(cardLines({ ...base, results: { ...results, wins: 0, best: 0, form: Array(10).fill('loss') } }, true), ['一位玩家', '打了 994 局。']);
assert.equal(cardLines({ ...base, days: [2, 0, 3] }, true)[1], '打了 5 局。');
assert.equal(cardLines({ ...base, career: { matches: 3, wins: 0 } }, true)[1], '打了 3 局。', '一局没赢的不写“赢了 0 局”');
assert.equal(cardLines({ ...base, career: { matches: 300, wins: 0 }, results }, true)[1], '打了 300 局。', '带了生涯总数的，不拿这段时间的输赢顶替');
assert.ok(cardLines({ ...base, heroes: [1] }, true)[1].startsWith('最常用的是'));
assert.deepEqual(cardLines({ ...base, career: { matches: 1, wins: 1 } }, false), ['A player', 'won 1 match.']);
assert.equal(cardLead({ ...base, career: { matches: 8104, wins: 7423 }, results }, true), '一共打了 8,104 局。最近一年胜率 91.9%，有 215 天在打，最长连胜 32 局。', '旁边的大数字是生涯的胜率，这段时间的写在这里');
assert.equal(cardLead({ ...base, career: { matches: 8104, wins: 7423 }, results: { ...results, wins: 0, best: 0 } }, true), '一共打了 8,104 局。最近一年有 215 天在打。', '一局没赢的不写“胜率 0%”');
assert.equal(cardLead({ ...base, results, filtered: true }, true), '最近一年里选了 994 局，其中 990 局分出输赢，有 215 天在打。这里只有挑选过的一部分对局。', '连胜照全部对局的先后数，挑选过的不写');
/* 不是整整一年的，从哪天写到哪天。 */
const short = { start: day(2026, 12, 20), end: today, results: { total: 10, wins: 6, decided: 8, best: 3, form: Array(8).fill('win'), active: 4 } };
assert.equal(cardLead({ ...short, career: { matches: 8104, wins: 7423 } }, true), '一共打了 8,104 局。2026 年 12 月 20 日至 12 月 24 日，打了 10 局，其中 8 局分出输赢，胜率 75%，有 4 天在打，最长连胜 3 局。', '只读到公开几局的，说清楚只有这几天');
assert.equal(cardLead(short, true), '2026 年 12 月 20 日至 12 月 24 日，一共打了 10 局，其中 8 局分出输赢，有 4 天在打，最长连胜 3 局。');
assert.equal(cardLead({ ...short, career: { matches: 10, wins: 0 } }, true), '2026 年 12 月 20 日至 12 月 24 日，有 4 天在打，最长连胜 3 局。', '生涯一局没赢的，标题写了“打了 10 局”，不再写一遍');
assert.ok(cardLead({ ...base, start: today - 365, results }, true).startsWith('2025 年 12 月 24 日至'), '差 365 天的有 366 天，不写成“最近一年”');
assert.equal(cardLead({ ...short, results: { ...short.results, wins: 0, best: 0 } }, true), '2026 年 12 月 20 日至 12 月 24 日，有 4 天在打。', '标题写了“打了 10 局”，不再写一遍');
assert.equal(cardLead({ ...base, start: day(2026, 1, 1), results: { ...results, best: 1 } }, true), '2026 年一共打了 994 局，其中 990 局分出输赢，有 215 天在打。');
/* 写着“最近一年”、还没过完的一年时，注明截至哪一天。 */
assert.equal(cardUntil({ ...base, results }, true), '截至 2026 年 12 月 24 日');
assert.equal(cardUntil({ ...base, results }, false), 'As of Dec 24, 2026');
assert.equal(cardUntil({ ...base, start: day(2026, 1, 1), results }, true), '截至 2026 年 12 月 24 日');
assert.equal(cardUntil({ start: day(2025, 1, 1), end: day(2025, 12, 31), results }, true), '', '过完了的一年不用注明');
assert.equal(cardUntil({ start: day(2028, 1, 2), end: day(2028, 12, 31), results }, true), '截至 2028 年 12 月 31 日', '闰年最后一天看的“最近一年”');
assert.equal(cardUntil(short, true), '', '写了从哪天到哪天的不用注明');
assert.equal(cardLead({ start: day(2027, 1, 1), end: day(2027, 1, 1), results: { ...short.results, active: 1 } }, true), '2027 年 1 月 1 日，一共打了 10 局，其中 8 局分出输赢，最长连胜 3 局。', '元旦只有一天，不写成一年');
assert.equal(cardUntil({ ...base, heroes: [1] }, true), '', '只带了角色的，下面那句写着日期');
assert.equal(cardUntil({ ...base, career: { matches: 3, wins: 1 } }, true), '截至 2026 年 12 月 24 日', '只有生涯总数的也注明');
assert.equal(cardLead({ start: today, end: today, results: { total: 5, wins: 4, decided: 5, best: 3, form: Array(5).fill('win'), active: 1 }, filtered: true }, true), '2026 年 12 月 24 日。这里只有挑选过的一部分对局。');
assert.equal(cardLead({ ...base, results: { ...results, best: 1 } }, true), '最近一年一共打了 994 局，其中 990 局分出输赢，有 215 天在打。', '连胜一局不算连胜');
assert.equal(cardLead({ ...base, heroes: [1] }, true), '2025 年 12 月 25 日至 2026 年 12 月 24 日。', '只带了角色也写明是哪段时间的');
assert.equal(plain(cardLead({ ...base, career: { matches: 8104, wins: 7423 }, results }, false)), '8,104 matches in all. In the last year: 91.9% won, played on 215 days, 32 wins in a row at best.');
assert.equal(cardLead({ ...base, career: { matches: 1, wins: 1 } }, false), '1 match in all.');
assert.equal(cardLead({ ...base, days: [2, 0, 3], end: base.start + 2 }, true).includes('5 局'), false, '标题写了“打了 5 局”，不再写一遍');

/* 从真的战绩做一张，编进链接再读出来，几种勾法说的话都是完整的句子。 */
{
  const records = Array.from({ length: 40 }, (_, i) => row(at(2026, 12, 24) - i * 40_000_000, i % 4 ? 1 : 3, i % 9 ? COOP : PRACTICE, 1 + (i % 3)));
  const { start, end } = calendarRange(today);
  const period = profilePeriod(records, gameCatalog.modes, start, end);
  assert.equal(period.stats.total, 40);
  assert.equal(calendarDay(new Date(records[0].time)), today);
  for (let mask = 1; mask < 8; mask += 1) {
    const fields = { name: false, gameNick: true, gameUid: false, results: Boolean(mask & 1), heroes: Boolean(mask & 2), calendar: Boolean(mask & 4) };
    const hash = shareableCardHash(createCard(period, '', fields, false, undefined, undefined, { nick: '示例玩家' }));
    assert.ok(hash, `第 ${mask} 种勾法做不出链接`);
    const card = decodeCard(hash);
    assert.ok(card);
    for (const zh of [true, false]) {
      const text = [...cardLines(card, zh), cardLead(card, zh)].join('|');
      assert.ok(!/undefined|NaN|null|，。|，，|年，|: \./u.test(text), text);
      assert.ok(cardLines(card, zh)[1].endsWith(zh ? '。' : '.'));
    }
  }
}

console.log('[OK] 战绩主页和名片的数字、日期、说法');
