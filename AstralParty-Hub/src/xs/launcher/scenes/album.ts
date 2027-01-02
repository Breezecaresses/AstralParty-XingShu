/* 看过底栏上的哪些小场景、第一次是什么时候，只记在这台电脑上。 */

const KEY = 'xingshu.launcher.dockFigures.seen';
const two = (value: number) => String(value).padStart(2, '0');

/** 场景的 id → 第一次看到的时间，写成“2027-01-01 21:15”。最早只记日子，那些没有后半截。 */
export type Album = Readonly<Record<string, string>>;

export const momentOf = (now: Date) => `${now.getFullYear()}-${two(now.getMonth() + 1)}-${two(now.getDate())} ${two(now.getHours())}:${two(now.getMinutes())}`;
export const isMoment = (when: unknown): when is string => {
  if (typeof when !== 'string') return false;
  const match = /^(\d{4})-(\d\d)-(\d\d)(?: (\d\d):(\d\d))?$/.exec(when);
  if (!match) return false;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  if (month < 1 || month > 12 || day < 1) return false;
  const maxDay = new Date(year, month, 0).getDate();
  if (day > maxDay) return false;
  if (match[4] !== undefined) {
    const hour = Number(match[4]);
    const minute = Number(match[5]);
    if (hour > 23 || minute > 59) return false;
  }
  return true;
};

let kept: Record<string, string> | undefined;

/** 记录里可能有别的东西，只认写对了的。 */
export function readAlbum(text: string | null): Record<string, string> {
  try {
    const all: unknown = JSON.parse(text ?? '{}');
    if (!all || typeof all !== 'object' || Array.isArray(all)) return {};
    return Object.fromEntries(Object.entries(all).filter(([id, when]) => /^[a-z-]{1,40}$/.test(id) && isMoment(when)).slice(0, 200)) as Record<string, string>;
  } catch {
    return {};
  }
}

const load = () => {
  try {
    return readAlbum(localStorage.getItem(KEY));
  } catch {
    return {};
  }
};

export const album = (): Album => (kept ??= load());

/** 看到了。只记第一次。场景露面时用 medals/case.ts 的 saw，它会一起记到这里和成就里。 */
export function noteSeen(ids: readonly string[], now = new Date()) {
  const news = ids.filter((id) => !album()[id]);
  if (!news.length) return;
  const when = momentOf(now);
  kept = { ...album(), ...Object.fromEntries(news.map((id) => [id, when])) };
  try {
    localStorage.setItem(KEY, JSON.stringify(kept));
  } catch {
    // 存不了，这次打开期间也算数。
  }
}
