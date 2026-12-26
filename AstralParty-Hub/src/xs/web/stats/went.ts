import { useCallback, useState, type MouseEvent } from 'react';
import { useLocation } from 'react-router-dom';
import { isPlain } from '../twice';

/** 从统计页的哪一行点开了别处，那时是浏览器历史里的哪一条。 */
let went = { key: '', id: '' };

/**
 * back 是刚看完回来的那一行，不是回来的就是空的。
 * leave 放在放清单的那一块的 onClickCapture 上：点了里面的链接，记下是哪一行（最近的 data-id）。
 */
export function useWent(): { back: string; leave: (event: MouseEvent) => void } {
  const { key } = useLocation();
  const [back] = useState(() => (went.key === key ? went.id : ''));
  const leave = useCallback((event: MouseEvent) => {
    if (!isPlain(event) || !(event.target instanceof Element) || !event.target.closest('a')) return;
    const id = event.target.closest<HTMLElement>('[data-id]')?.dataset.id;
    if (id !== undefined) went = { key, id };
  }, [key]);
  return { back, leave };
}
