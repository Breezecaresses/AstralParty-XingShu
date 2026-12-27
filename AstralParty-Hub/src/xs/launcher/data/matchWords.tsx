import { platformName } from '../../../shared/gameLibrary';
import type { matchResult } from '../../../shared/matchResults';

export type MatchOutcome = ReturnType<typeof matchResult>;

/** 方块里的一个字：赢了、输了、第几名。 */
function resultMark(result: MatchOutcome, zh: boolean): string {
  if (result.outcome === 'unknown') return '—';
  if (result.kind === 'pve') return result.outcome === 'win' ? (zh ? '胜' : 'W') : zh ? '负' : 'L';
  return result.label.replace('#', '');
}

/** 方块旁边的一句：这一局算什么结果。 */
export function resultWords(result: MatchOutcome, zh: boolean): string {
  if (result.outcome === 'unknown') {
    if (result.label === '—') return zh ? '结果未知' : 'Unknown result';
    return zh ? `${result.label}，不计名次` : `${result.labelEn}, unranked`;
  }
  if (result.kind === 'pve') return zh ? (result.outcome === 'win' ? '通关' : '未通关') : result.labelEn;
  const rank = result.label.replace('#', '');
  return zh ? `第 ${rank} 名` : `Rank ${rank}`;
}

/** 赢了的是深色格，其余是浅色格，和模组棋盘的亮、灭一个意思。粉色留给“现在选中的”。 */
export function ResultTile({ result, zh }: { result: MatchOutcome; zh: boolean }) {
  return (
    <span className="xs-tile xs-match-tile" data-win={result.outcome === 'win' || undefined} aria-hidden="true">
      {resultMark(result, zh)}
    </span>
  );
}

const CHANNELS: Record<string, [zh: string, en: string]> = {
  // 共用的叫法带着“ · 云端”，放进一句话里读不通。
  PHONE_CN: ['手机号账号', 'Phone account'],
  STEAM_CN: ['Steam 国服', 'Steam CN'],
  STEAM_GLOBAL: ['Steam 国际服', 'Steam Global'],
  BILIBILI: ['B 站', 'Bilibili'],
};

export const channelName = (platform: string, zh: boolean) => CHANNELS[platform]?.[zh ? 0 : 1] ?? platformName(platform);

/** 战绩里的时间有的是秒，有的是毫秒，账号资料里是一串日期。 */
const moment = (time: number | string) => new Date(typeof time === 'number' && time < 1e12 ? time * 1000 : time);
const midnight = (date: Date) => new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
const englishDate = (year?: 'numeric') => new Intl.DateTimeFormat('en-US', {
  timeZone: 'UTC', month: 'short', day: 'numeric', year,
});
let shortDate: Intl.DateTimeFormat | undefined;
let fullDate: Intl.DateTimeFormat | undefined;

/** 哪一天：今天、昨天、12 月 21 日。不是今年的才写年份。 */
export function dayWords(time: number | string, zh: boolean): string {
  const date = moment(time);
  const now = new Date();
  const days = Math.round((midnight(now) - midnight(date)) / 86_400_000);
  if (days === 0) return zh ? '今天' : 'Today';
  if (days === 1) return zh ? '昨天' : 'Yesterday';
  const year = date.getFullYear() === now.getFullYear() ? undefined : date.getFullYear();
  if (zh) return `${year ? `${year} 年 ` : ''}${date.getMonth() + 1} 月 ${date.getDate()} 日`;
  // 按当前时区取当地年月日，只让格式器排版。这样上千局共用两种格式，切换时区后也不会沿用旧时区。
  const localDay = new Date(0).setUTCFullYear(date.getFullYear(), date.getMonth(), date.getDate());
  if (!Number.isFinite(localDay)) {
    return date.toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: year ? 'numeric' : undefined });
  }
  const formatter = year ? (fullDate ??= englishDate('numeric')) : (shortDate ??= englishDate());
  return formatter.format(localDay);
}

export function clockWords(time: number | string): string {
  const date = moment(time);
  return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`;
}

/** 写在一句话里的时刻：今天 01:40。英文的今天、昨天在句子里不大写。 */
export const whenWords = (time: number | string, zh: boolean) =>
  `${dayWords(time, zh).replace(/^(Today|Yesterday)$/, (day) => day.toLowerCase())} ${clockWords(time)}`;

/** 战绩和结算对不上的原因，shared/matchResults.ts 只写了中文，英文界面用这里的。 */
const ISSUES_EN: Record<string, string> = {
  '战绩与结算的对局模式不一致': 'The record and the settlement name different modes',
  '结算中出现多个本人席位': 'The settlement lists you more than once',
  '结算名单中未找到本人': 'You are not in the settlement',
  '战绩与回放的通关结果不一致': 'The record and the replay disagree on the result',
  '结算席位不足，无法核实名次': 'The settlement is missing players, so the rank cannot be checked',
  '结算中有重复名次': 'Two players share a rank in the settlement',
  '结算中未找到战绩名次': 'Nobody in the settlement has the recorded rank',
  '战绩名次与本人结算名次不一致': 'The recorded rank differs from the one in the settlement',
};
export const issueWords = (issue: string, zh: boolean) => (zh ? issue : ISSUES_EN[issue] ?? issue);

/** 接在汉字后面用：“于今天 01:40”，“于 12 月 21 日 01:40”。 */
export const sinceWords = (time: number | string) => whenWords(time, true).replace(/^\d/, ' $&');
