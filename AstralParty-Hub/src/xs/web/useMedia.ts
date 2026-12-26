import { useCallback, useSyncExternalStore } from 'react';

/** 屏幕现在符不符合这个条件，变了会重画。 */
export function useMedia(query: string): boolean {
  const subscribe = useCallback((changed: () => void) => {
    const media = window.matchMedia(query);
    media.addEventListener('change', changed);
    return () => media.removeEventListener('change', changed);
  }, [query]);
  return useSyncExternalStore(subscribe, () => window.matchMedia(query).matches);
}

/**
 * 用手机的摆法：宽度摆不下完整的一圈棋盘，或者手机横着拿、太矮。
 * 网页外壳换成底栏也是这个条件，样式表里写的是同一句，改的时候一起改。
 */
export const SMALL = '(max-width: 700px), (max-width: 1000px) and (max-height: 499px)';

/** 没有鼠标，只能用手指点。 */
export const FINGER = '(hover: none)';

/** 系统里开了“减少动态效果”。 */
export const CALM = '(prefers-reduced-motion: reduce)';

export const isCalm = () => window.matchMedia(CALM).matches;
