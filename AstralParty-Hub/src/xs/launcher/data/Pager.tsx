import { useEffect, useRef } from 'react';

/** 换了一页、换了筛选以后，回到清单开头接着看。开头本来就看得到时不动。返回的 ref 挂在清单最上面那一块。 */
export function useListTop<T extends HTMLElement>(shown: string) {
  const top = useRef<T>(null);
  const before = useRef(shown);
  useEffect(() => {
    if (before.current === shown) return;
    before.current = shown;
    const node = top.current;
    const view = node?.closest('.xs-shell-content');
    if (node && view && node.getBoundingClientRect().top < view.getBoundingClientRect().top) node.scrollIntoView({ block: 'start' });
  }, [shown]);
  return top;
}

/** 上一页、第几页、下一页。到头的那一边留着焦点，只是点了不动。 */
export function Pager({ page, pages, onTurn, zh }: { page: number; pages: number; onTurn: (page: number) => void; zh: boolean }) {
  if (pages < 2) return null;
  const turn = (words: string, to: number) => {
    const off = to < 0 || to >= pages;
    return (
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={off || undefined} onClick={() => !off && onTurn(to)}>
        {words}
      </button>
    );
  };
  return (
    <nav className="xs-data-pager" aria-label={zh ? '翻页' : 'Pages'}>
      {turn(zh ? '上一页' : 'Previous', page - 1)}
      <span aria-live="polite">{zh ? `第 ${page + 1} 页，共 ${pages} 页` : `Page ${page + 1} of ${pages}`}</span>
      {turn(zh ? '下一页' : 'Next', page + 1)}
    </nav>
  );
}
