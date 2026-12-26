import { useLayoutEffect, useRef, type RefObject } from 'react';
import { useKept } from '../stats/useKept';
import { isCalm, SMALL } from '../useMedia';

/** 展开的内容至少露出这么高，才看得出它开了。 */
const ENOUGH = 96;

/**
 * 点了一行：右边放得下聊天窗口的，焦点到那边去看；放不下的，在这一行下面展开，再点收起。
 * 点的是屏幕最下面那一行时，展开的内容全在屏幕外面，看着像没有反应：页面往上带一点，这一行自己不走出去。
 */
export function useOpen(box: RefObject<HTMLElement | null>, wide: boolean, name: string, first: readonly string[] = []) {
  const [open, setOpen] = useKept<readonly string[]>(name, first);
  const fresh = useRef('');
  useLayoutEffect(() => {
    const id = fresh.current;
    fresh.current = '';
    const row = id && box.current?.querySelector(`[data-id="${CSS.escape(id)}"]`);
    const talk = row && row.querySelector('.xsbt-inline')?.getBoundingClientRect();
    if (!talk) return;
    // 手机上面停着筛选，下面有一排去处，都会挡住。
    const [head, foot] = window.matchMedia(SMALL).matches ? [60, 64] : [72, 0];
    const floor = window.innerHeight - foot;
    if (floor - talk.top >= Math.min(ENOUGH, talk.height)) return;
    const by = Math.min(talk.bottom + 12 - floor, row.getBoundingClientRect().top - head);
    if (by > 0) window.scrollBy({ top: by, behavior: isCalm() ? 'instant' : 'smooth' });
  }, [open, box]);

  const flip = (id: string) => {
    if (wide) {
      box.current?.querySelector<HTMLElement>('.xsl-side .xsbt-talk')?.focus();
      return;
    }
    const was = open.includes(id);
    if (!was) fresh.current = id;
    setOpen(was ? open.filter((one) => one !== id) : [...open, id]);
  };
  return { open, flip };
}
