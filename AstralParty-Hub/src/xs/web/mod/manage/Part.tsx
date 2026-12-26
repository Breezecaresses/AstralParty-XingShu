import type { ReactNode } from 'react';
import type { PartId } from './useManage';

/** 一节。左边的节名滚到这里来，焦点也落在标题上。 */
export function Part({ id, title, lead, children }: { id: PartId; title: string; lead?: ReactNode; children: ReactNode }) {
  return (
    <section id={`xsm-${id}`} className="xsm-part" aria-labelledby={`xsm-${id}-title`}>
      <h2 id={`xsm-${id}-title`} className="xs-serif" tabIndex={-1}>{title}</h2>
      {lead && <p className="xsm-lead">{lead}</p>}
      {children}
    </section>
  );
}
