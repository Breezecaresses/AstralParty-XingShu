import { useEffect, useRef, useState, type RefObject } from 'react';

/** 快翻到了才为真：很下面的东西，等要看了再去取。 */
export function useNear<T extends HTMLElement>(margin = '500px'): [RefObject<T | null>, boolean] {
  const ref = useRef<T>(null);
  const [near, setNear] = useState(false);
  useEffect(() => {
    const el = ref.current;
    if (!el || near) return undefined;
    const watch = new IntersectionObserver((entries) => {
      if (entries.some((entry) => entry.isIntersecting)) setNear(true);
    }, { rootMargin: margin });
    watch.observe(el);
    return () => watch.disconnect();
  }, [margin, near]);
  return [ref, near];
}
