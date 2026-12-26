import type { ReactNode } from 'react';
import { Mark } from '../launcher/Glyph';

/** 系统自带的下拉框，照现在选中的那一项定宽。boxed 的有底色，单独放着也看得出能点。 */
export function Pick({ label, value, boxed = false, onChange, children }: { label: string; value: string; boxed?: boolean; onChange: (value: string) => void; children: ReactNode }) {
  return (
    <span className="xsw-pick" data-boxed={boxed || undefined}>
      <select aria-label={label} value={value} onChange={(event) => onChange(event.target.value)}>{children}</select>
      <Mark name="down" />
    </span>
  );
}
