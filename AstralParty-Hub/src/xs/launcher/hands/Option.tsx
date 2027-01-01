import type { ReactNode } from 'react';
import { Mark } from '../Glyph';

/** 几条路里选一条，点了就走。main 是推荐的那一条，一处最多一个；open 是点了在下面展开的。 */
export function Option({ title, note, main = false, open, onClick }: { title: string; note: ReactNode; main?: boolean; open?: boolean; onClick: () => void }) {
  return (
    <button type="button" className="xs-hands-op" data-main={main || undefined} aria-expanded={open} onClick={onClick}>
      <span>
        <strong>{title}</strong>
        <small>{note}</small>
      </span>
      <Mark name={open === undefined ? 'go' : 'down'} />
    </button>
  );
}
