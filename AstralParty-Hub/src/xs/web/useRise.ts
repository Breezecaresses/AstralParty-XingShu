import { useCallback, useEffect, useRef, type RefObject } from 'react';
import { FINGER, isCalm, SMALL } from './useMedia';

/**
 * 手机和平板上，弹出来的键盘挡住下半屏：去搜索框时把它带到最上面，找到的才看得见。
 * 去过一次以后，下面一直留够一屏高：找到的多一条少一条，搜索框都不动。
 * row 放在搜索框那一行上，rise 接在输入框的 onFocus 上。上面有东西停着的，用 scroll-margin-top 让开。
 */
export function useRise<T extends HTMLElement>(): { row: RefObject<T | null>; rise: () => void } {
  const row = useRef<T>(null);
  const grown = useRef<HTMLElement | null>(null);
  const rise = useCallback(() => {
    const at = row.current;
    const page = at?.closest('main');
    if (!at || !page || !window.matchMedia(`${FINGER}, ${SMALL}`).matches) return;
    grown.current = page;
    page.style.minHeight = `${Math.ceil(at.getBoundingClientRect().top - page.getBoundingClientRect().top + window.innerHeight)}px`;
    at.scrollIntoView({ block: 'start', behavior: isCalm() ? 'instant' : 'smooth' });
  }, []);
  useEffect(() => () => {
    grown.current?.style.removeProperty('min-height');
  }, []);
  return { row, rise };
}
