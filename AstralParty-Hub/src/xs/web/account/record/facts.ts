/** 战绩主页和名片上的数字、日期和说法。只有计算，好写测试。 */

import { characterName, gameCatalog } from '../../../../shared/gameLibrary.ts';
import { matchResult } from '../../../../shared/matchResults.ts';
import { careerTotals } from '../../../../shared/personalStats.ts';
import { calendarDay, DAY_MS, type PlayerHistory, type ProfileMatch } from '../../../../shared/playerProfile.ts';
import { cardActiveDays, type ProfileCard } from '../../../../shared/profileCard.ts';
import type { ProfileCloudStatus } from '../../../../shared/profileHistoryLoader.ts';

/** 一千以上加逗号。 */
export const say = (n: number) => n.toLocaleString('en-US');

/** 英文里的几局。 */
const some = (n: number) => `${say(n)} ${n === 1 ? 'match' : 'matches'}`;

/** 赢了百分之几，写到小数点后一位。不是全赢的不写 100%，赢过的不写 0%。 */
export function rateOf(wins: number, decided: number): number {
  if (decided <= 0) return 0;
  const rate = Math.round((wins * 1000) / decided) / 10;
  if (wins < decided && rate >= 100) return 99.9;
  if (wins > 0 && rate <= 0) return 0.1;
  return rate;
}

export const percent = (wins: number, decided: number) => `${rateOf(wins, decided).toFixed(1).replace(/\.0$/u, '')}%`;

/* -- 日期 ------------------------------------------------------------------------- */

const WEEK = ['日', '一', '二', '三', '四', '五', '六'];
const dayStart = (day: number) => new Date(day * DAY_MS);

/** 这一天怎么写：和今天同一年的不写年份。near 时，今天和昨天直接写成今天、昨天。 */
export function dateOf(day: number, today: number, zh: boolean, near = false): string {
  if (near && day === today) return zh ? '今天' : 'today';
  if (near && day === today - 1) return zh ? '昨天' : 'yesterday';
  const at = dayStart(day);
  const old = at.getUTCFullYear() !== dayStart(today).getUTCFullYear();
  if (zh) return `${old ? `${at.getUTCFullYear()} 年 ` : ''}${at.getUTCMonth() + 1} 月 ${at.getUTCDate()} 日`;
  return at.toLocaleDateString('en-US', { month: 'short', day: 'numeric', timeZone: 'UTC', ...(old ? { year: 'numeric' } : {}) });
}

/** 从哪天到哪天，写在名片上：年份总要写，整整一年的只写年份。 */
export function spanOf(start: number, end: number, zh: boolean): string {
  const [from, to] = [dayStart(start), dayStart(end)];
  const year = from.getUTCFullYear();
  const same = year === to.getUTCFullYear();
  if (same && from.getUTCMonth() === 0 && from.getUTCDate() === 1 && to.getUTCMonth() === 11 && to.getUTCDate() === 31) return zh ? `${year} 年` : String(year);
  const say = (day: number, full: boolean) => (zh ? dateOf(day, full ? 0 : day, true) : dateOf(day, full ? 0 : day, false));
  if (start === end) return say(start, true);
  return zh ? `${say(start, true)}至 ${say(end, !same)}` : `${say(start, !same)} – ${say(end, true)}`;
}

export function weekOf(day: number, zh: boolean): string {
  const at = dayStart(day);
  return zh ? `星期${WEEK[at.getUTCDay()]}` : at.toLocaleDateString('en-US', { weekday: 'long', timeZone: 'UTC' });
}

export function clockOf(time: number): string {
  const at = new Date(time);
  return `${at.getHours()}:${String(at.getMinutes()).padStart(2, '0')}`;
}

/** 这一局是什么时候打的：今天 21:56、12 月 3 日 20:14。 */
export function whenOf(time: number, today: number, zh: boolean): string {
  const date = dateOf(calendarDay(new Date(time)), today, zh, true);
  return `${zh ? date : date.charAt(0).toUpperCase() + date.slice(1)} ${clockOf(time)}`;
}

/* -- 一局的结果 --------------------------------------------------------------------- */

export interface Told {
  won: boolean;
  /** 分得出输赢。组队局、练习局没有个人名次，不算。 */
  known: boolean;
  /** 方块上的几个字。 */
  mark: string;
  /** 接在角色名字后面的半句话。 */
  said: string;
  /** 没有个人名次的，拆成短的半句和补充的一句，写大字的地方不会折行。 */
  short?: string;
  note?: string;
}

const NTH = ['', 'first', 'second', 'third', 'fourth'];

export function resultOf({ rank, mapId }: Pick<ProfileMatch, 'rank' | 'mapId'>, zh: boolean): Told {
  const { kind, outcome, label, labelEn } = matchResult(rank, mapId, gameCatalog.modes);
  const won = outcome === 'win';
  if (outcome === 'unknown') {
    if (label === '—') return { won, known: false, mark: zh ? '未知' : 'Unknown', said: zh ? '结果未知' : 'result unknown' };
    const [short, note] = zh ? [`${label}局`, '没有个人名次'] : [labelEn.toLowerCase().replace('pvp', 'PvP'), 'no personal rank'];
    return { won, known: false, mark: zh ? label : labelEn, said: zh ? `${short}${note}` : `${short} has ${note}`, short, note };
  }
  if (kind === 'pve') return { won, known: true, mark: zh ? (won ? '胜' : '负') : won ? 'Win' : 'Loss', said: zh ? (won ? '赢了' : '输了') : won ? 'won' : 'lost' };
  return {
    won,
    known: true,
    mark: zh ? `第 ${rank} 名` : `#${rank}`,
    said: zh ? (won ? '拿了第一名' : `第 ${rank} 名`) : `finished ${NTH[rank] ?? `#${rank}`}`,
  };
}

/* -- 最上面那一句 -------------------------------------------------------------------- */

export interface Sum {
  /** 用的是游戏里的生涯总数，还是星枢收录的这些局。 */
  from: 'career' | 'kept';
  matches: number;
  wins: number;
  /** 分得出输赢的有几局。 */
  decided: number;
}

/** 有生涯总数就用生涯的，没有就数收录的。生涯的比收录的还少，说明它是旧的，也数收录的。 */
export function sumOf({ career, records }: Pick<PlayerHistory, 'career' | 'records'>): Sum {
  const totals = careerTotals(career);
  if (totals && totals.matches >= records.length) return { from: 'career', ...totals, decided: totals.matches };
  let wins = 0;
  let decided = 0;
  for (const { rank, mapId } of records) {
    const { outcome } = matchResult(rank, mapId, gameCatalog.modes);
    if (outcome !== 'unknown') decided += 1;
    if (outcome === 'win') wins += 1;
  }
  return { from: 'kept', matches: records.length, wins, decided };
}

/** 大标题，两行。few 是只读到了公开的最近几局。写在里面的局数和旁边的胜率是同一个分母：分得出输赢的才算。 */
export function headline({ from, matches, wins, decided }: Sum, zh: boolean, few = false): [string, string] {
  if (!matches) return zh ? ['只读到了', '常用角色的统计。'] : ['Only your most played', 'characters loaded.'];
  const near = few && from === 'kept';
  if (!wins) return zh ? ['吉星派对里，', `你${near ? '最近' : ''}打了 ${say(matches)} 局。`] : ['In Astral Party,', `you ${near ? 'recently ' : ''}played ${some(matches)}.`];
  const won = zh ? `你赢了 ${say(wins)} 局。` : `you won ${some(wins)}.`;
  if (from === 'career') return [zh ? '吉星派对里，' : 'In Astral Party,', won];
  const all = decided === matches;
  if (near) return [zh ? `最近${all ? '的' : '分出输赢的'} ${say(decided)} 局里，` : `Of your last ${some(decided)}${all ? '' : ' with a result'},`, won];
  return [zh ? `${all ? '收录的' : '分出输赢的'} ${say(decided)} 局里，` : `Of ${some(decided)} ${all ? 'on file' : 'with a result'},`, won];
}

/** 最近一年的几个数字。 */
export interface Lately {
  total: number;
  active: number;
  best: number;
}

/** 大标题下面的一句。lately 是最近一年的；last 是最近一局在哪一天；没有收录对局、只有公开的几局时两样都没有。 */
export function leadOf(sum: Sum, lately: Lately | null, last: number | null, today: number, zh: boolean, few = false): string {
  if (!sum.matches) return zh ? '总场次和每一局暂时没有读到。' : 'Your totals and matches could not be read for now.';
  const parts: string[] = [];
  const rest = sum.matches - sum.decided;
  if (sum.from === 'career' && sum.wins) parts.push(zh ? `一共打了 ${say(sum.matches)} 局。` : `${some(sum.matches)} in all.`);
  if (!sum.decided) parts.push(zh ? '这些对局没有个人名次，算不出胜率。' : 'These matches have no personal rank, so there is no win rate.');
  else if (rest && sum.wins) {
    // 标题里只数了分得出输赢的，剩下的在这里交代。
    parts.push(few ? (zh ? `另外 ${say(rest)} 局没有个人名次。` : `${say(rest)} more ${rest === 1 ? 'has' : 'have'} no personal rank.`)
      : zh ? `一共收录了 ${say(sum.matches)} 局。` : `${some(sum.matches)} on file in all.`);
  }
  if (lately?.total) {
    const best = lately.best > 1 ? (zh ? `，最长连胜 ${lately.best} 局` : `, with ${lately.best} wins in a row at best`) : '';
    parts.push(zh ? `最近一年有 ${lately.active} 天在打${best}。` : `Played on ${lately.active} ${lately.active === 1 ? 'day' : 'days'} in the last year${best}.`);
  } else if (lately && last !== null) parts.push(zh ? `最近一局在 ${dateOf(last, today, true)}。` : `Last played on ${dateOf(last, today, false)}.`);
  return parts.join(zh ? '' : ' ');
}

/* -- 日历 ------------------------------------------------------------------------- */

/** 日历下面的一句：这段时间赢了几局。一局没赢的、不算输赢的不写。看最近一年时不写连胜，大标题下面已经写过。 */
export function yearTold({ wins, decided, longestWinStreak }: { wins: number; decided: number; longestWinStreak: number }, lately: boolean, zh: boolean): string {
  if (!wins || !decided) return '';
  const best = lately ? 0 : longestWinStreak;
  if (zh) return `赢了 ${say(wins)} 局，胜率 ${percent(wins, decided)}${best > 1 ? `，最长连胜 ${best} 局` : ''}。`;
  return `${say(wins)} won, ${percent(wins, decided)}${best > 1 ? `, ${best} in a row at best` : ''}.`;
}

/** 一天打了几局，分成五档。 */
export const levelOf = (count: number) => (count === 0 ? 0 : count < 3 ? 1 : count < 6 ? 2 : count < 10 ? 3 : 4);

/** 第一天前面空几格。一列是一个星期，从星期一开始。 */
export const leadIn = (start: number) => (dayStart(start).getUTCDay() + 6) % 7;

export const weeksOf = (start: number, days: number) => Math.ceil((leadIn(start) + days) / 7);

/** 日历排多少列。一年还没过完的也留出一整年的位置，格子才一样大。 */
export const columnsOf = (start: number, days: number) => Math.max(53, weeksOf(start, days));

/** 每个月的名字写在哪一列。最后一列写不下，不写。 */
export function monthsOf(start: number, days: number): { col: number; month: number }[] {
  const lead = leadIn(start);
  const last = columnsOf(start, days) - 1;
  const found: { col: number; month: number }[] = [];
  for (let i = 0; i < days; i += 1) {
    const at = dayStart(start + i);
    if (at.getUTCDate() !== 1 && !(i === 0 && at.getUTCDate() <= 7)) continue;
    const col = Math.floor((i + lead) / 7);
    if (col < last) found.push({ col, month: at.getUTCMonth() });
  }
  return found;
}

/** 日历看哪一年。对局是从新到旧排的。没有选过：最近一年里有对局就看最近一年，没有就看最后打过的那一年。 */
export function yearOf(records: readonly Pick<ProfileMatch, 'time'>[], chosen: number | null | undefined, today: number) {
  const years = [...new Set(records.map(({ time }) => new Date(time).getFullYear()))].sort((a, b) => b - a);
  const gone = chosen != null && !years.includes(chosen);
  if (chosen !== undefined && !gone) return { year: chosen ?? undefined, years, gone };
  const newest = records.length ? calendarDay(new Date(records[0].time)) : today;
  return { year: newest < today - 364 ? years[0] : undefined, years, gone };
}

/** 只读到公开的最近几局时，说的是哪段时间：从最早那一局到今天。隔了一年以上的，到最近一局为止，最多往前算一年。对局是从新到旧排的。 */
export function fewRange(records: readonly Pick<ProfileMatch, 'time'>[], today: number): { start: number; end: number } {
  if (!records.length) return { start: today, end: today };
  const [newest, oldest] = [records[0], records[records.length - 1]].map(({ time }) => calendarDay(new Date(time)));
  const end = today - oldest < 365 ? today : newest;
  return { start: Math.max(oldest, end - 364), end };
}

/** 方向键在有对局的日子之间走：上下是前一个、后一个，左右是隔一个星期最近的那一个。 */
export function stepFrom(at: number, key: string, on: readonly number[]): number | undefined {
  const before = on.filter((day) => day < at);
  const after = on.filter((day) => day > at);
  const near = (days: readonly number[], aim: number) => days.reduce<number | undefined>((best, day) => (best === undefined || Math.abs(day - aim) < Math.abs(best - aim) ? day : best), undefined);
  switch (key) {
    case 'Home': return on[0];
    case 'End': return on[on.length - 1];
    case 'ArrowUp': return before[before.length - 1];
    case 'ArrowDown': return after[0];
    case 'ArrowLeft': return near(before, at - 7);
    case 'ArrowRight': return near(after, at + 7);
    default: return undefined;
  }
}

/** 指着的那一天：打了几局，赢了几局。名片上只有局数，不说输赢。 */
export function dayTold({ count, wins, decided }: { count: number; wins?: number; decided?: number }, zh: boolean): string {
  if (!count) return zh ? '没有对局' : 'No matches';
  const vain = decided === undefined ? 0 : count - decided;
  if (zh) return `打了 ${count} 局${decided ? `，赢了 ${wins} 局` : ''}${vain ? `，${decided ? `有 ${vain} 局` : count > 1 ? '都' : ''}不算输赢` : ''}`;
  return `${count} ${count === 1 ? 'match' : 'matches'}${decided ? `, ${wins} won` : ''}${vain ? `, ${decided ? `${vain} with ` : ''}no result` : ''}`;
}

/* -- 常用角色 ----------------------------------------------------------------------- */

/* -- 名片 ------------------------------------------------------------------------- */

const played = (card: ProfileCard) => card.results?.total ?? card.days?.reduce((sum, count) => sum + count, 0);

/** 名片最上面的两行：是谁，和名片里最要紧的一句。带了什么就说什么。 */
export function cardLines(card: ProfileCard, zh: boolean): [string, string] {
  const { career, results, careerHeroes, heroes } = card;
  const total = career?.matches ?? played(card);
  const top = careerHeroes?.[0]?.id ?? heroes?.[0];
  // 和旁边的胜率是同一个分母：分得出输赢的才算。
  const what = career?.wins ? (zh ? `赢了 ${say(career.wins)} 局。` : `won ${some(career.wins)}.`)
    : results?.wins && !career ? (zh ? `${say(results.decided)} 局里赢了 ${say(results.wins)} 局。` : `won ${say(results.wins)} of ${some(results.decided)}.`)
      : total ? (zh ? `打了 ${say(total)} 局。` : `played ${some(total)}.`)
        : top ? (zh ? `最常用的是${characterName(top)}。` : `mostly plays ${characterName(top)}.`) : zh ? '的战绩。' : 'on record.';
  return [card.game?.nick || card.name || (zh ? '一位玩家' : 'A player'), what];
}

/** 名片说的是哪段时间。最近一年的、某一年的写短的，别的从哪天写到哪天。open 是写短了以后看不出到哪一天为止。 */
function cardSpan({ start, end }: ProfileCard, zh: boolean): { said: string; short: boolean; open: boolean } {
  const [from, to] = [dayStart(start), dayStart(end)];
  const year = from.getUTCFullYear();
  if (start !== end && from.getUTCMonth() === 0 && from.getUTCDate() === 1 && year === to.getUTCFullYear()) {
    return { said: zh ? `${year} 年` : `In ${year}`, short: true, open: to.getUTCMonth() !== 11 || to.getUTCDate() !== 31 };
  }
  if (end - start === 364) return { said: zh ? '最近一年' : 'In the last year', short: true, open: true };
  return { said: spanOf(start, end, zh), short: false, open: false };
}

/** 写着“最近一年”、写着还没过完的一年时，另外注明截至哪一天：名片往往过一阵子才被人打开。 */
export function cardUntil(card: ProfileCard, zh: boolean): string {
  if (!cardSpan(card, zh).open || (!played(card) && card.heroes?.length)) return '';
  return zh ? `截至 ${dateOf(card.end, 0, true)}` : `As of ${dateOf(card.end, 0, false)}`;
}

/** 名片上大标题下面的一段：一共多少局，这段时间打了多少，是不是挑选过的。 */
export function cardLead(card: ProfileCard, zh: boolean): string {
  const { start, end, career, results, filtered } = card;
  const total = played(card);
  const active = cardActiveDays(card);
  const { short, said: span } = cardSpan(card, zh);
  /** 标题里写过的局数，这里不再写一遍。 */
  const told = career ? (career.wins ? 0 : career.matches) : results?.wins ? results.decided : total;
  const part = (!career || (career.wins && !short)) && results?.wins && results.decided < results.total ? results.decided : 0;
  // 连胜是照全部对局的先后数的。只挑了一部分时不写：“45 局里赢了 45 局，最长连胜 2 局”读着像写错了。
  const best = filtered ? 0 : results?.best ?? 0;
  /** 旁边的大数字是生涯的胜率，这段时间的写在这里。 */
  const rate = career?.wins && results?.wins ? percent(results.wins, results.decided) : '';
  const parts: string[] = [];
  if (career?.wins) parts.push(zh ? `一共打了 ${say(career.matches)} 局。` : `${some(career.matches)} in all.`);
  if (total) {
    // 有生涯总数的，最近一年打了几局就不写了：说得太长，反而看不到后面。
    const many = total !== told && !(career && short);
    const bits = zh
      ? [many && `${filtered ? `${short ? '里' : ''}选了` : career ? '打了' : '一共打了'} ${say(total)} 局`, part && `其中 ${say(part)} 局分出输赢`, rate && `胜率 ${rate}`, active !== undefined && start !== end && `有 ${active} 天在打`, best > 1 && `最长连胜 ${best} 局`]
      : [many && `${some(total)}${filtered ? ' picked' : ''}`, part && `${say(part)} with a result`, rate && `${rate} won`, active !== undefined && start !== end && `played on ${active} ${active === 1 ? 'day' : 'days'}`, best > 1 && `${best} wins in a row at best`];
    const said = bits.filter(Boolean).join(zh ? '，' : ', ');
    if (said) parts.push(zh ? `${span}${short ? '' : '，'}${said}。` : `${span}: ${said}.`);
    else if (!short) parts.push(zh ? `${span}。` : `${span}.`);
  } else if (card.heroes?.length) parts.push(zh ? `${spanOf(start, end, true)}。` : `${spanOf(start, end, false)}.`);
  if (filtered) parts.push(zh ? '这里只有挑选过的一部分对局。' : 'Only a hand-picked part of the matches is shown.');
  return parts.join(zh ? '' : ' ');
}

/* -- 只看得到公开的几局时，怎么看到全部 ------------------------------------------------------ */

export type Ask = 'verify' | 'signin' | 'again' | 'other' | 'denied' | 'sync' | 'retry' | 'storage';

const ASKS: Partial<Record<ProfileCloudStatus, Ask>> = {
  'signed-out': 'signin',
  'signed-in': 'sync',
  expired: 'again',
  mismatch: 'other',
  forbidden: 'denied',
  network: 'retry',
  limit: 'retry',
  storage: 'storage',
};

/** 还没有查清楚的，先不说。 */
export const askOf = (verified: boolean, cloud: ProfileCloudStatus | undefined): Ask | null => (verified ? (cloud && ASKS[cloud]) ?? null : 'verify');
