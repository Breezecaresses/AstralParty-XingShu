import type { CSSProperties, ReactNode } from 'react';
import { straight, widthOf } from '../mods/words';
import { useZh } from '../shell';
import './head.css';

/** 手机上一行最多写得下几个字。再长的分成两行，字才不会太小。 */
const ONE_LINE = 13;

/** 每一格开头的一句话。字号跟着字数走，一行放得下；lines 是要分成两行写的。 */
export function Head({ lines, children }: { lines: readonly string[]; children?: ReactNode }) {
  const zh = useZh();
  const shown = lines.map((line) => (zh ? line : straight(line)));
  const width = Math.max(...shown.map(widthOf), 6);
  return (
    <header className="xsa-head" data-long={width > ONE_LINE || undefined} style={{ '--w': width.toFixed(2) } as CSSProperties}>
      <h1 className="xs-serif">{shown.map((line) => <span key={line}>{line} </span>)}</h1>
      {children}
    </header>
  );
}
