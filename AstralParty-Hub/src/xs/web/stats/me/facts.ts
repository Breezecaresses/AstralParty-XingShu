/** 我的战绩：一个人的几句话、角色和名次怎么写、一局结算里的数字。只有计算，好写测试。 */

import { gameCatalog } from '../../../../shared/gameLibrary.ts';
import { matchMode, uniquePlacement } from '../../../../shared/matchResults.ts';
import type { GroupStats, PersonalStats } from '../../../../shared/personalStats.ts';
import { calendarDay, type PlayerHistory, type ProfileMatch } from '../../../../shared/playerProfile.ts';
import { PROFILE_CACHE_MS } from '../../../../shared/profileRequests.ts';
import { hasCompleteRoster } from '../../../../shared/replayEvidence.ts';
import { plainRichGameName } from '../../../../shared/richGameName.ts';
import type { ReplayPlayerReport, ReplaySummaryReport } from '../../../../shared/webCloudClient.ts';
import { dateOf, headline, percent, rateOf, resultOf, say, type Sum } from '../../account/record/facts.ts';
import type { Level } from '../address.ts';
import { levelName, mapName, mean } from '../facts.ts';

export type Lines = [string, string];

/* -- 要查谁 ------------------------------------------------------------------------ */

/** 地址里、输入框里写的 UID。空格、全角数字、前面多余的 0 都认；bad 是写了，但不是 UID。 */
export function readUid(text: string | null | undefined): { uid: string; bad: boolean } {
  const clean = (text ?? '').normalize('NFKC').replace(/\s+/gu, '');
  if (!clean) return { uid: '', bad: false };
  const uid = /^\d{1,18}$/u.test(clean) ? clean.replace(/^0+/u, '') : '';
  return { uid, bad: !uid };
}

/* -- 没有查到 ----------------------------------------------------------------------- */

const wordsOf = (error: unknown) => (error instanceof Error ? error.message : String(error));
const OFFLINE = /Failed to fetch|NetworkError|Load failed|无法连接/iu;
/** 查询太频繁，又没有说要等多久的，等这么久。毫秒。 */
const PAUSE = 15_000;

function untilOf(error: unknown, now: number): number {
  const { until, retryAt } = (error ?? {}) as { until?: unknown; retryAt?: unknown };
  const at = [until, retryAt].find((one): one is number => typeof one === 'number' && one > now);
  return at ?? now + PAUSE;
}

/** 没有这个人、查得太频繁、网络断了、别的。until 是等到什么时候才能再查，不用等的是 0。 */
export interface Trouble {
  why: 'missing' | 'limit' | 'network' | 'failed';
  until: number;
}

export function troubleOf(error: unknown, now: number): Trouble {
  const words = wordsOf(error);
  // 游戏服务器对不存在的 UID 答复 10013。
  if (/code 10013\b/u.test(words)) return { why: 'missing', until: 0 };
  if (/HTTP 429\b|频繁/u.test(words)) return { why: 'limit', until: untilOf(error, now) };
  // 自己取消的不会问到这里来，剩下的是等得太久。
  if (OFFLINE.test(words) || (error instanceof Error && error.name === 'AbortError')) return { why: 'network', until: 0 };
  return { why: 'failed', until: 0 };
}

/** 一局的结算没有读到：官方已经删掉（服务器把官方答复的 HTTP 404 写在原因里）、太频繁、正在解析别的、太慢、网络断了、别的。 */
export interface Miss {
  why: 'gone' | 'limit' | 'busy' | 'slow' | 'network' | 'failed';
  until: number;
}

export function missOf(error: unknown, now: number): Miss {
  const words = wordsOf(error);
  if (/HTTP 404\b/u.test(words)) return { why: 'gone', until: 0 };
  if (/HTTP 429\b|频繁|受限/u.test(words)) return { why: 'limit', until: untilOf(error, now) };
  if (/正在解析其他回放/u.test(words)) return { why: 'busy', until: 0 };
  if (/超时/u.test(words)) return { why: 'slow', until: 0 };
  if (OFFLINE.test(words)) return { why: 'network', until: 0 };
  return { why: 'failed', until: 0 };
}

/* -- 自己同步过的 ---------------------------------------------------------------------- */

/** 刚同步过、最近一局刚打完的：公开的那几局里不会有更新的，不用再查。和战绩主页用的是同一段时间。 */
export const isFresh = ({ observedAt, records }: Pick<PlayerHistory, 'observedAt' | 'records'>, now: number) =>
  [observedAt, records[0]?.time].some((time) => time !== undefined && time > now - PROFILE_CACHE_MS);

/** 公开的最近几局没有读到时，写明画着的是哪天同步的。 */
export function syncedSaid(observedAt: number | undefined, today: number, zh: boolean): string {
  if (observedAt === undefined) return zh ? '没有读到公开的最近几局，这里是上次同步的。' : 'Your public matches did not load. This is from the last sync.';
  const day = calendarDay(new Date(observedAt));
  const near = day === today || day === today - 1;
  const date = dateOf(day, today, zh, true);
  return zh ? `没有读到公开的最近几局，这里是${near ? date : ` ${date}`}同步的。` : `Your public matches did not load. This was synced ${near ? '' : 'on '}${date}.`;
}

/* -- 最上面那两句 -------------------------------------------------------------------- */

/** 最近十局，从新到旧：赢了、没有赢，没有个人名次、结果说不准的是空的。 */
export const lastOf = (records: readonly Pick<ProfileMatch, 'rank' | 'mapId'>[]): (boolean | null)[] => records.slice(0, 10).map((row) => {
  const { known, won } = resultOf(row, true);
  return known ? won : null;
});

export interface Seen {
  name: string;
  /** 看的是登录着的这个人自己。 */
  self: boolean;
  /** 只有公开的最近几局。 */
  few: boolean;
  level?: number;
  sum: Sum;
  stats: PersonalStats;
  /** 下面列着的最近几局各是什么结果。 */
  last: readonly (boolean | null)[];
}

/** 大标题。看自己的写“你”，看别人的写名字。 */
export function titleOf({ name, self, few, sum }: Pick<Seen, 'name' | 'self' | 'few' | 'sum'>, zh: boolean): Lines {
  const { from, matches, wins, decided } = sum;
  if (!matches) {
    if (self) return zh ? ['你最近', '没有对局。'] : ['You have no', 'recent matches.'];
    return zh ? [`${name}，`, '最近没有对局。'] : [name, 'has no recent matches.'];
  }
  if (self) return headline(sum, zh, few);
  const some = `${say(matches)} ${matches === 1 ? 'match' : 'matches'}`;
  if (from === 'career') return zh ? [`${name}，`, wins ? `赢了 ${say(wins)} 局。` : `打了 ${say(matches)} 局。`] : [name, wins ? `won ${say(wins)} of ${some}.` : `played ${some}.`];
  if (!wins) return zh ? [`${name}，`, `最近打了 ${say(matches)} 局。`] : [name, `recently played ${some}.`];
  if (zh) return [`${name}，`, `${decided === matches ? '最近' : '最近分出输赢的'} ${say(decided)} 局赢了 ${say(wins)} 局。`];
  return [name, `won ${say(wins)} of the last ${say(decided)}${decided === matches ? '' : ' with a result'}.`];
}

/** 最近几局的胜率和平时比。四舍五入以后差不到 1 个百分点的算一样。 */
function against(recent: number, usual: number, zh: boolean): string {
  const gap = Math.round(recent - usual);
  const by = Math.abs(gap);
  if (!gap) return zh ? '胜率和平时差不多' : 'about the usual win rate';
  return zh ? `胜率比平时${gap > 0 ? '高' : '低'} ${by} 个百分点` : `${by} ${by === 1 ? 'point' : 'points'} ${gap > 0 ? 'above' : 'below'} the usual win rate`;
}

/** 最近 n 局里，分出输赢的 known 局赢了 won 局。不是每一局都分得出输赢的，说清楚有几局。 */
function lately(n: number, known: number, won: number, zh: boolean): string {
  if (n === 1) return zh ? `最近一局${won ? '赢了' : '输了'}` : `${won ? 'Won' : 'Lost'} the latest match`;
  if (known === n) {
    if (won === n) return zh ? `最近 ${n} 局全赢了` : `Won all of the last ${n}`;
    if (!won) return zh ? `最近 ${n} 局都没有赢` : `Won none of the last ${n}`;
    return zh ? `最近 ${n} 局赢了 ${won} 局` : `Won ${won} of the last ${n}`;
  }
  if (known === 1) return zh ? `最近 ${n} 局里只有 1 局分出输赢，${won ? '赢了' : '输了'}` : `Of the last ${n}, only 1 had a result, a ${won ? 'win' : 'loss'}`;
  const end = won === known ? (zh ? '全赢了' : 'all were won') : won ? (zh ? `赢了 ${won} 局` : `${won} ${won === 1 ? 'was' : 'were'} won`) : zh ? '都没有赢' : 'none were won';
  return zh ? `最近 ${n} 局里有 ${known} 局分出输赢，${end}` : `Of the last ${n}, ${known} had a result and ${end}`;
}

/** 大标题下面的一段：多少级、一共多少局、最近怎么样、连胜连败。标题里写过的不再写。 */
export function leadOf({ self, few, level, sum, stats, last }: Seen, zh: boolean): string {
  const parts: string[] = [];
  const total = sum.from === 'career' && sum.wins > 0 ? (zh ? `一共打了 ${say(sum.matches)} 局` : self ? `${say(sum.matches)} matches in all` : '') : '';
  const first = [level ? (zh ? `${level} 级` : `Level ${level}`) : '', total].filter(Boolean).join(zh ? '，' : ', ');
  if (first) parts.push(zh ? `${first}。` : `${first}.`);
  if (!sum.matches) return parts.join('');

  const { currentStreak, longestWinStreak: best } = stats;
  const n = last.length;
  const known = last.filter((one) => one !== null).length;
  const won = last.filter(Boolean).length;
  /** 标题里已经写了“最近几局赢了几局”。 */
  const told = sum.from === 'kept' && few;
  const swept = n > 1 && known === n && (won === n || won === 0);
  /** 最新的一局不算输赢，连胜就断在那里了。 */
  const streak = currentStreak && currentStreak.length > 1 && last[0] !== null ? currentStreak : null;
  const bits: string[] = [];
  if (known && !told) {
    bits.push(lately(n, known, won, zh));
    if (sum.decided >= USUAL && known >= ENOUGH) bits.push(against((won * 100) / known, rateOf(sum.wins, sum.decided), zh));
  }
  // 最近几局全赢、全输的，连胜就不用再说一遍；只知道最近几局时，也不知道是从哪一局开始连着的。
  if (streak && !(swept && (few || streak.length <= n))) {
    bits.push(zh ? `目前 ${streak.length} 连${streak.outcome === 'win' ? '胜' : '败'}` : `${streak.length} ${streak.outcome === 'win' ? 'wins' : 'losses'} in a row right now`);
  }
  if (!few && best > 1 && !(streak?.outcome === 'win' && streak.length === best)) bits.push(zh ? `最长 ${best} 连胜` : `${best} in a row at best`);
  // 都不算输赢的先说清楚，后面才接“最长几连胜”。
  if (!n) parts.push(zh ? '没有读到最近的对局。' : 'No recent matches were found.');
  else if (!known) parts.push(n === 1 ? (zh ? '最近一局不算输赢。' : 'The latest match counts as neither a win nor a loss.') : zh ? `最近 ${n} 局都不算输赢。` : `The last ${n} matches count as neither wins nor losses.`);
  if (bits.length) parts.push(zh ? `${bits.join('，')}。` : `${bits[0].charAt(0).toUpperCase()}${bits.join(', ').slice(1)}.`);
  return parts.join(zh ? '' : ' ');
}

/* -- 角色、模式、名次 ----------------------------------------------------------------- */

/** 分出输赢的满这么多局，才写胜率、才和平时比。 */
export const ENOUGH = 5;
/** 一共分出输赢的满这么多局，才说得上“平时”。 */
const USUAL = 30;

/** 这个角色、这个模式打得怎么样。 */
export function groupSaid({ decided, wins }: Pick<GroupStats, 'decided' | 'wins'>, zh: boolean): string {
  if (!decided) return zh ? '不算输赢' : 'No result';
  if (decided < ENOUGH) return zh ? `赢了 ${wins} 局` : `${wins} won`;
  return zh ? `胜率 ${percent(wins, decided)}` : `${percent(wins, decided)} won`;
}

/** 平均第几名，只有个人对战才有。 */
export const placeSaid = (average: number | null, zh: boolean) => (average === null ? '' : zh ? `平均第 ${mean(average)} 名` : `Average #${mean(average)}`);

/** 一行小方格：一格是 unit 局，从左往右是赢的、没有赢的、不算输赢的。三个数是各到这一格的百分之几为止。 */
export function cellsOf({ matches, wins, decided }: Pick<GroupStats, 'matches' | 'wins' | 'decided'>, unit: number): { won: number; known: number; all: number }[] {
  const part = (n: number, i: number) => Math.round(Math.min(Math.max(n / unit - i, 0), 1) * 100);
  // 最后一格的零头太小的不画，至少画一格。
  const count = Math.max(1, Math.ceil(matches / unit - 0.06));
  return Array.from({ length: count }, (_, i) => {
    const all = Math.max(part(matches, i), 7);
    return { won: part(wins, i), known: decided < matches ? Math.min(part(decided, i), all) : all, all };
  });
}

/** 个人对战每个名次各拿过几次，没拿过的也列出来。 */
export function ranksOf(counts: Readonly<Record<number, number>>): { rank: number; n: number; share: number }[] {
  const total = Object.values(counts).reduce((sum, n) => sum + n, 0);
  if (!total) return [];
  const last = Math.min(8, Math.max(4, ...Object.keys(counts).map(Number)));
  return Array.from({ length: last }, (_, i) => ({ rank: i + 1, n: counts[i + 1] ?? 0, share: ((counts[i + 1] ?? 0) * 100) / total }));
}

/* -- 一局的结算 ---------------------------------------------------------------------- */

/** 投出几次 6 点服务器给了，共用的类型里没有写。 */
export type Settled = ReplayPlayerReport & { battleDiceSixCount?: number };

export type StatKey = 'totalDamage' | 'realDamage' | 'pkDamageMax' | 'killCount' | 'totalInjured' | 'totalDie' | 'treatmentScore' | 'movePoint' | 'battleDiceSixCount' | 'stars' | 'totalGold' | 'transferOut' | 'transferIn';

/** 照游戏里的叫法（2026-12-13 的文本表）。前面是打架，中间是走路和骰子，后面是星星和星币。 */
export const STATS: readonly { key: StatKey; zh: string; en: string }[] = [
  { key: 'totalDamage', zh: '输出伤害', en: 'Damage' },
  { key: 'realDamage', zh: '有效伤害', en: 'Effective' },
  { key: 'pkDamageMax', zh: '单次最高', en: 'Best hit' },
  { key: 'killCount', zh: '击倒', en: 'Knockouts' },
  { key: 'totalInjured', zh: '承受伤害', en: 'Taken' },
  { key: 'totalDie', zh: '被击倒', en: 'Downed' },
  { key: 'treatmentScore', zh: '治疗评分', en: 'Healing' },
  { key: 'movePoint', zh: '移动步数', en: 'Steps' },
  { key: 'battleDiceSixCount', zh: '投出 6 点', en: 'Sixes' },
  { key: 'stars', zh: '星星', en: 'Stars' },
  { key: 'totalGold', zh: '累计星币', en: 'Coins' },
  { key: 'transferOut', zh: '转出星币', en: 'Given' },
  { key: 'transferIn', zh: '转入星币', en: 'Received' },
];

/** 这一项每个人是多少、在这一局里占百分之几。没有记录的是空的；谁都没有记录的整项不写。 */
export function sharesOf(players: readonly Settled[], key: StatKey): { value: number | null; share: number }[] | null {
  const values = players.map((player) => {
    const value = player[key];
    return typeof value === 'number' && Number.isFinite(value) ? value : null;
  });
  if (values.every((value) => value === null)) return null;
  const total = values.reduce<number>((sum, value) => sum + Math.max(value ?? 0, 0), 0);
  return values.map((value) => ({ value, share: value && total ? (Math.max(value, 0) * 100) / total : 0 }));
}

/** 个人对战：每个人都是自己打自己的，拿名次。 */
const isDuel = (report: ReplaySummaryReport) => report.players.length > 1 && matchMode(report.meta.modeId, gameCatalog.modes) === 'individual' && hasCompleteRoster(report);

/** 第几名。不是个人对战的、有两个人写着同一名的，都没有。 */
export function rankOf(report: ReplaySummaryReport, player: ReplayPlayerReport): number | undefined {
  const { rank } = player;
  if (rank == null || !isDuel(report)) return undefined;
  return uniquePlacement(rank, report.players)?.id === player.id ? rank : undefined;
}

/** 个人对战照名次排，别的照号位排。 */
export function seated(report: ReplaySummaryReport): Settled[] {
  const at = (player: Settled) => rankOf(report, player) ?? 99;
  return [...(report.players as Settled[])].sort((a, b) => at(a) - at(b) || a.slot - b.slot);
}

/** 这一局里比得出来的每一项。谁都没有记录的不列；不是合作局、又谁都没有转过星币的，不列转出和转入。 */
export function columnsOf(report: ReplaySummaryReport) {
  const players = seated(report);
  const coop = matchMode(report.meta.modeId, gameCatalog.modes) === 'pve';
  return STATS.flatMap((stat) => {
    const cells = sharesOf(players, stat.key);
    const idle = !coop && (stat.key === 'transferOut' || stat.key === 'transferIn') && cells?.every(({ value }) => !value);
    return cells && !idle ? [{ ...stat, cells }] : [];
  });
}

/** 坐几号位。早先的回放有从 0 数起的，共用的代码已经理成 P1 到 P4；理不清是几号的是 0。 */
export const seatOf = ({ label }: Pick<ReplayPlayerReport, 'label'>) => Number(/^P([1-8])$/u.exec(label.trim())?.[1] ?? 0);

export function nickOf(player: Pick<ReplayPlayerReport, 'nick' | 'label'>, zh: boolean): string {
  const seat = seatOf(player);
  return plainRichGameName(player.nick, seat ? (zh ? `${seat} 号位的玩家` : `Player ${seat}`) : zh ? '没有名字的玩家' : 'Unnamed player');
}

const LEVELS: Readonly<Record<string, Level>> = { 普通: 'normal', 困难: 'hard', 噩梦: 'nightmare', 疯狂: 'crazy', 极限: 'extreme' };

/** 在哪张地图、什么难度、结果怎么样。 */
export function settleTitle(report: ReplaySummaryReport, zh: boolean): string {
  const { meta, players } = report;
  const map = mapName(meta.mapName) || (zh ? '这张地图' : 'This map');
  const said = meta.difficultyName.trim().replace(/难度$/u, '');
  const level = LEVELS[said];
  const place = zh ? `${said && `${said}难度的`}${map}` : `${map}${said && `, ${level ? levelName(level, false) : said}`}`;
  let end = '';
  if (matchMode(meta.modeId, gameCatalog.modes) === 'pve') {
    const win: unknown = meta.win;
    if (typeof win === 'boolean' || win === 0 || win === 1) end = win ? (zh ? '通关了' : 'cleared') : zh ? '没有通关' : 'not cleared';
  } else {
    const first = players.find((player) => rankOf(report, player) === 1);
    if (first) end = zh ? `${nickOf(first, true)}拿了第一名` : `${nickOf(first, false)} finished first`;
  }
  if (zh) return `${place}${end && `，${end}`}。`;
  return `${place}${end && `: ${end}`}.`;
}

/** 打了几轮、用了多久。 */
export function settleSaid({ meta: { rounds, durationSec } }: Pick<ReplaySummaryReport, 'meta'>, zh: boolean): string {
  const seconds = Number.isFinite(durationSec) && durationSec > 0 ? Math.round(durationSec) : 0;
  const [m, s] = [Math.floor(seconds / 60), seconds % 60];
  const time = zh ? [m && `${m} 分${s ? '' : '钟'}`, s && `${s} 秒`].filter(Boolean).join(' ') : [m && `${m} min`, s && `${s} s`].filter(Boolean).join(' ');
  const bits = zh
    ? [rounds > 0 && `打了 ${rounds} 轮`, time && `用了 ${time}`]
    : [rounds > 0 && `${rounds} ${rounds === 1 ? 'round' : 'rounds'}`, time];
  const said = bits.filter(Boolean).join(zh ? '，' : ', ');
  return said && `${said}${zh ? '。' : '.'}`;
}
