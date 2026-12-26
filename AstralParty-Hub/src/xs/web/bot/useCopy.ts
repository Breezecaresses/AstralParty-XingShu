import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { copyText } from '../copyText';
import { tell } from '../tell';

/** 刚复制的那一句。spot 说的是页面上哪一个气泡；ok 是真的复制上了没有。 */
export interface Copied {
  spot: string;
  ok: boolean;
  said: string;
}

type Copy = (spot: string, text: string, said: string, failed: string, bubble: HTMLElement) => void;

const CopyContext = createContext<{ copied: Copied | null; copy: Copy }>({ copied: null, copy: () => {} });
export const CopyProvider = CopyContext.Provider;
export const useCopied = () => useContext(CopyContext);

/** 没有复制上，就替人选中，按一下复制键就行。和复制的一样，选到要自己填的地方为止。 */
function pick(bubble: HTMLElement) {
  const range = document.createRange();
  range.selectNodeContents(bubble);
  const hole = bubble.querySelector('i');
  if (hole) range.setEndBefore(hole);
  const selection = window.getSelection();
  selection?.removeAllRanges();
  selection?.addRange(range);
}

/** 整页共用一份：复制了一句，前一句的“已复制”就收起来。 */
export function useCopy() {
  const [copied, setCopied] = useState<Copied | null>(null);
  const turn = useRef(0);
  useEffect(() => {
    if (!copied) return undefined;
    // 没有复制上的，要留够时间看清楚、自己动手复制。
    const timer = window.setTimeout(() => setCopied(null), copied.ok ? 2600 : 8000);
    return () => window.clearTimeout(timer);
  }, [copied]);
  const copy = useCallback<Copy>(async (spot, text, said, failed, bubble) => {
    turn.current += 1;
    const mine = turn.current;
    const ok = await copyText(text);
    if (mine !== turn.current) return;
    if (!ok) pick(bubble);
    const words = ok ? said : failed;
    setCopied({ spot, ok, said: words });
    tell(words);
  }, []);
  return { copied, copy };
}
