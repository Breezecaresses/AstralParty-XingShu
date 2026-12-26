import type { CSSProperties } from 'react';
import { useZh } from '../../shell';
import { percent, rateOf } from './facts';

/** 胜率：一百个小格，赢百分之几就亮几格，最后一格按零头填一截。fresh 是刚读到的，依次点亮。 */
export function Rate({ wins, decided, fresh = false, waiting = false }: { wins: number; decided: number; fresh?: boolean; waiting?: boolean }) {
  const zh = useZh();
  const rate = rateOf(wins, decided);
  const full = Math.floor(rate);
  const rest = Math.round((rate - full) * 100);
  const told = decided ? (zh ? `胜率 ${percent(wins, decided)}` : `${percent(wins, decided)} won`) : waiting ? '' : zh ? '没有胜率' : 'No win rate';
  return (
    <>
      <div className="xsl-art xsr-rate" data-fresh={fresh || undefined} aria-hidden="true">
        {Array.from({ length: 100 }, (_, i) => (
          <i key={i} data-on={i < full ? 'all' : i === full && rest > 7 ? 'part' : undefined} style={{ '--i': i, '--rest': `${rest}%` } as CSSProperties} />
        ))}
      </div>
      <h3 className="xs-serif" aria-hidden={!told || undefined}>{told || '\u00a0'}</h3>
    </>
  );
}
