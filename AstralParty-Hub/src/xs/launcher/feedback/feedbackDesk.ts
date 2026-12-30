import { useSyncExternalStore } from 'react';
import type { FeedbackSeed } from '../../../shared/feedbackLink';
import { hushSent } from '../../feedback/sending.ts';

/** 启动器里的“问题反馈”开没开着。小猫、检查与反馈页、设置、出错页都能打开它，所以放在页面外面。 */
export interface FeedbackDesk {
  open: boolean;
  /** 直接写一条，带着已经知道的；空的就是先看清单。每次打开都是新的一份。 */
  seed: FeedbackSeed | null;
  /** 自己写的有新进展，还没有看过。 */
  news: boolean;
}

let now: FeedbackDesk = { open: false, seed: null, news: false };
const listeners = new Set<() => void>();
const set = (next: Partial<FeedbackDesk>) => {
  now = { ...now, ...next };
  listeners.forEach((tell) => tell());
};

export const feedbackDesk = {
  /** 传了 seed 就直接到“写反馈”那一步。 */
  open: (seed: FeedbackSeed | null = null) => {
    // 开着时已经看到“已提交”了，不再说一遍；关着时等到的留着，打开才看得到。
    if (now.open) hushSent();
    set({ open: true, seed });
  },
  close: () => {
    hushSent();
    set({ open: false, seed: null });
  },
  setNews: (news: boolean) => { if (news !== now.news) set({ news }); },
};

const subscribe = (tell: () => void) => {
  listeners.add(tell);
  return () => { listeners.delete(tell); };
};

export const useFeedbackDesk = () => useSyncExternalStore(subscribe, () => now, () => now);

/* -- 小猫露不露面，只记在这台电脑上 -- */

const CAT = 'xingshu.launcher.feedbackCat';
const catReaders = new Set<() => void>();
let shown = true;
try {
  shown = localStorage.getItem(CAT) !== 'off';
} catch {
  // 读不了就露面。
}

const showCat = (on: boolean) => {
  shown = on;
  try {
    localStorage.setItem(CAT, on ? 'on' : 'off');
  } catch {
    // 存不了，这次打开期间也算数。
  }
  catReaders.forEach((tell) => tell());
};

const readCat = (tell: () => void) => {
  catReaders.add(tell);
  return () => { catReaders.delete(tell); };
};

export const useCatShown = () => [useSyncExternalStore(readCat, () => shown, () => shown), showCat] as const;
