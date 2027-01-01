/* 看过底栏上的哪些小场景、第一次是什么时候，只记在这台电脑上。 */

const KEY = 'xingshu.launcher.dockFigures.seen';

/** 场景的 id → 第一次看到的时间，写成“2027-01-01 21:15”。最早只记日子，那些没有后半截。 */
export type Album = Readonly<Record<string, string>>;

let kept: Record<string, string> | undefined;

/** 记录里可能有别的东西，只认写对了的。 */
export function readAlbum(text: string | null): Record<string, string> {
  try {
    const all: unknown = JSON.parse(text ?? '{}');
    if (!all || typeof all !== 'object' || Array.isArray(all)) return {};
    return Object.fromEntries(Object.entries(all).filter(([id, when]) => /^[a-z-]{1,40}$/.test(id) && typeof when === 'string' && /^\d{4}-\d\d-\d\d( \d\d:\d\d)?$/.test(when)).slice(0, 200)) as Record<string, string>;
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

/** 看到了。只记第一次。 */
export function noteSeen(ids: readonly string[], now = new Date()) {
  const news = ids.filter((id) => !album()[id]);
  if (!news.length) return;
  const two = (value: number) => String(value).padStart(2, '0');
  const when = `${now.getFullYear()}-${two(now.getMonth() + 1)}-${two(now.getDate())} ${two(now.getHours())}:${two(now.getMinutes())}`;
  kept = { ...album(), ...Object.fromEntries(news.map((id) => [id, when])) };
  try {
    localStorage.setItem(KEY, JSON.stringify(kept));
  } catch {
    // 存不了，这次打开期间也算数。
  }
}
