/* 看过底栏上的哪些小场景、第一次是哪一天，只记在这台电脑上。 */

const KEY = 'xingshu.launcher.dockFigures.seen';

/** 场景的 id → 第一次看到的日子，写成“2027-01-01”。 */
export type Album = Readonly<Record<string, string>>;

let kept: Record<string, string> | undefined;

/** 记录里可能有别的东西，只认写对了的。 */
export function readAlbum(text: string | null): Record<string, string> {
  try {
    const all: unknown = JSON.parse(text ?? '{}');
    if (!all || typeof all !== 'object' || Array.isArray(all)) return {};
    return Object.fromEntries(Object.entries(all).filter(([id, day]) => /^[a-z-]{1,40}$/.test(id) && typeof day === 'string' && /^\d{4}-\d\d-\d\d$/.test(day)).slice(0, 200)) as Record<string, string>;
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
export function noteSeen(ids: readonly string[], today = new Date()) {
  const news = ids.filter((id) => !album()[id]);
  if (!news.length) return;
  const day = [today.getFullYear(), String(today.getMonth() + 1).padStart(2, '0'), String(today.getDate()).padStart(2, '0')].join('-');
  kept = { ...album(), ...Object.fromEntries(news.map((id) => [id, day])) };
  try {
    localStorage.setItem(KEY, JSON.stringify(kept));
  } catch {
    // 存不了，这次打开期间也算数。
  }
}
