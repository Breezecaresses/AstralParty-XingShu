import { useCallback, useLayoutEffect, useRef, type RefObject } from 'react';

/**
 * 点“收起”以后，上面短了一大截，按钮跟着跑到屏幕外面，眼前成了别的东西。
 * ref 放在按钮上，改之前叫一声 stay()：画好以后页面跟着滚，按钮还在手底下。
 */
export function useStay<T extends HTMLElement>(): { ref: RefObject<T | null>; stay: () => void } {
  const ref = useRef<T>(null);
  const top = useRef<number | null>(null);
  useLayoutEffect(() => {
    const was = top.current;
    top.current = null;
    if (was !== null && ref.current) window.scrollBy({ top: ref.current.getBoundingClientRect().top - was, behavior: 'instant' });
  });
  const stay = useCallback(() => {
    top.current = ref.current?.getBoundingClientRect().top ?? null;
  }, []);
  return { ref, stay };
}
