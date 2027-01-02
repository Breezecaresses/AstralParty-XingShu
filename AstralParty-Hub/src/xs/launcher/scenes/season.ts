/** 元旦到元宵节是过年的时候。小年到元宵节放舞狮这类春节才有的场景。 */
export type Season = 'winter' | 'spring';

/** 农历几月几日，读不出来时是空的。 */
export function lunarDay(date: Date): { month: number; day: number } | undefined {
  try {
    const parts = new Intl.DateTimeFormat('en-u-ca-chinese-nu-latn', { month: 'numeric', day: 'numeric' }).formatToParts(date);
    const read = (type: string) => Number.parseInt(parts.find((part) => part.type === type)?.value ?? '', 10);
    const [month, day] = [read('month'), read('day')];
    return month >= 1 && month <= 12 && day >= 1 && day <= 30 ? { month, day } : undefined;
  } catch {
    return undefined;
  }
}

/** 这两年的正月初一，合朔正好在半夜前后，浏览器自带的农历都差了一天，直接写明。 */
const NEW_YEARS: Record<number, number> = { 2027: Date.UTC(2027, 1, 6), 2030: Date.UTC(2030, 1, 3) };

/** 离正月初一过了几天，没有直接写明的年份是空的。 */
function sinceNewYear(date: Date): number | undefined {
  const newYear = NEW_YEARS[date.getFullYear()];
  return newYear && Math.round((Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) - newYear) / 86_400_000);
}

/** 是不是除夕或初一。除夕有的年份是廿九，有的是三十，所以看第二天是不是初一。 */
export function aroundNewYear(date: Date): boolean {
  const gone = sinceNewYear(date);
  if (gone !== undefined) return gone === -1 || gone === 0;
  return [0, 1].some((more) => {
    const lunar = lunarDay(new Date(date.getFullYear(), date.getMonth(), date.getDate() + more, 12));
    return lunar?.month === 1 && lunar.day === 1;
  });
}

/** 今天该放哪一类，不是过年的时候是空的。 */
export function seasonOf(date: Date): Season | undefined {
  const month = date.getMonth() + 1;
  if (month === 12) return date.getDate() === 31 ? 'winter' : undefined;
  if (month > 3) return undefined;
  const gone = sinceNewYear(date);
  if (gone !== undefined && gone >= -3) return gone < 15 ? 'spring' : undefined;
  const lunar = lunarDay(date);
  // 这台电脑算不出农历，就只在一月里放。
  if (!lunar) return month === 1 ? 'winter' : undefined;
  if (lunar.month === 1 && lunar.day <= 15) return 'spring';
  if (lunar.month === 12 && lunar.day >= 23) return 'spring';
  return lunar.month >= 11 ? 'winter' : undefined;
}
