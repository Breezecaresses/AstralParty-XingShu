import { useEffect, useRef, type MouseEvent, type ReactNode, type RefObject } from 'react';
import { useZh } from '../shell';
import { notYet } from '../twice';
import { useStay } from '../useStay';
import { useKept } from './useKept';

/** 只多出这么几行的，直接列完，不用再点一下。 */
const FEW = 2;

/**
 * 先列 few 行，点“查看全部”再列完，点开以后同一个按钮写“收起”。
 * list 放在 ul 上，guard 放在外面那一块的 onClickCapture 上：双击的第二下不会点进刚列出来的那一行。
 */
export function useFold(name: string, total: number, few: number, all: string): { list: RefObject<HTMLUListElement | null>; count: number; guard: (event: MouseEvent) => void; button: ReactNode } {
  const zh = useZh();
  const [open, setOpen] = useKept(name, false);
  const list = useRef<HTMLUListElement>(null);
  const { ref, stay } = useStay<HTMLButtonElement>();
  const moved = useRef(-Infinity);
  /** 用键盘点开的：焦点到新列出来的第一行，不然要从按钮往回走。 */
  const jump = useRef(false);
  useEffect(() => {
    if (!jump.current) return;
    jump.current = false;
    list.current?.children[few]?.querySelector('a')?.focus();
  }, [open, few]);
  const folds = total > few + FEW;
  return {
    list,
    count: folds && !open ? few : total,
    guard: (event) => notYet(event, moved.current),
    button: folds && (
      <button
        ref={ref}
        type="button"
        className="xs-btn xs-btn--outline xst-fold"
        aria-expanded={open}
        onClick={({ detail, timeStamp }) => {
          moved.current = timeStamp;
          jump.current = !open && !detail;
          if (open) stay();
          setOpen(!open);
        }}
      >
        {open ? (zh ? '收起' : 'Show fewer') : all}
      </button>
    ),
  };
}
