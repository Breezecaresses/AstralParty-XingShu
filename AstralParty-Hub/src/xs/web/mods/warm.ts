import type { WebMod } from './webMod';

type Preview = Pick<WebMod, 'cover' | 'head' | 'sub' | 'say'>;

const LIMIT = 24;
const FIRST = 8;
const SLOW = 4;

/** 普通网络一次两张，3G 一次一张。没有网络信息的浏览器用普通档。 */
function slots() {
  const { connection } = navigator as Navigator & { connection?: { saveData?: boolean; effectiveType?: string } };
  if (navigator.onLine === false || connection?.saveData || connection?.effectiveType?.endsWith('2g')) return 0;
  return connection?.effectiveType === '3g' ? 1 : 2;
}

/** 大标题按字分成许多份，只取这批模组用得着的。 */
export function warmLetters(mods: readonly Preview[]): void {
  const limit = slots();
  if (document.hidden || !limit || !mods.length) return;
  const words = mods.slice(0, limit === 1 ? SLOW : LIMIT).map((mod) => mod.head + mod.sub + mod.say).join('');
  if (words) void document.fonts?.load('900 16px "Noto Serif SC Variable"', words).catch(() => {});
}

// 棋盘、作者页和收藏页共用。一张图可能有几处在等，只有最后一处离开时才从队里撤掉。
const waiting = new Map<string, Set<symbol>>();
const taking = new Map<string, HTMLImageElement>();
const fetched = new Map<string, HTMLImageElement>();

// 仅在还有待取图片时监听。断网或切到省流量模式后可能已经没有在途请求来唤醒队列。
let listening = false;
function listenWhileWaiting() {
  const needed = waiting.size > 0;
  if (listening === needed) return;
  listening = needed;
  const { connection } = navigator as Navigator & { connection?: EventTarget };
  if (needed) {
    document.addEventListener('visibilitychange', pump);
    window.addEventListener('online', pump);
    connection?.addEventListener?.('change', pump);
  } else {
    document.removeEventListener('visibilitychange', pump);
    window.removeEventListener('online', pump);
    connection?.removeEventListener?.('change', pump);
  }
}

function pump() {
  const limit = slots();
  if (document.hidden || !limit) return;
  for (const src of waiting.keys()) {
    if (taking.size >= limit) break;
    waiting.delete(src);
    const image = new Image();
    taking.set(src, image);
    image.fetchPriority = 'low';
    const finish = () => {
      image.onload = image.onerror = null;
      taking.delete(src);
      pump();
    };
    image.onload = () => {
      fetched.set(src, image);
      if (fetched.size > LIMIT) fetched.delete(fetched.keys().next().value!);
      finish();
    };
    image.onerror = finish;
    image.src = src;
  }
  listenWhileWaiting();
}

export function warmCovers(mods: readonly Preview[]): () => void {
  const limit = slots();
  if (!limit) return () => {};
  const batch = Symbol();
  for (const { cover } of mods.slice(0, limit === 1 ? SLOW : LIMIT)) {
    if (!cover || fetched.has(cover) || taking.has(cover)) continue;
    const owners = waiting.get(cover) ?? new Set<symbol>();
    owners.add(batch);
    waiting.set(cover, owners);
  }
  if (waiting.size) {
    listenWhileWaiting();
    pump();
  }
  return () => {
    for (const [src, owners] of waiting) {
      if (owners.delete(batch) && !owners.size) waiting.delete(src);
    }
    listenWhileWaiting();
  };
}

/** 第一批跟着原来的时机，下一批等入场结束再看。标签页藏着时，回到前台才读棋盘位置。 */
export function warmBoard(visible: () => readonly Preview[], preload: () => void): () => void {
  const stops: Array<() => void> = [];
  let first: Set<Preview> | undefined;
  const run = () => {
    if (document.hidden) {
      document.addEventListener('visibilitychange', run, { once: true });
      return;
    }
    const limit = slots();
    if (!limit || (first && limit === 1)) return;
    const count = limit === 1 ? SLOW : first ? LIMIT - first.size : FIRST;
    const next = visible().filter((mod) => !first?.has(mod)).slice(0, count);
    if (!first && limit === 2) {
      if (next.length) preload();
      first = new Set(next);
      timer = window.setTimeout(run, 1800);
    }
    warmLetters(next);
    stops.push(warmCovers(next));
  };
  let timer = window.setTimeout(run, 1200);
  return () => {
    window.clearTimeout(timer);
    document.removeEventListener('visibilitychange', run);
    stops.forEach((stop) => stop());
  };
}
