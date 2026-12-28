import { memo, type CSSProperties, type ReactNode } from 'react';
import { Mark } from '../../launcher/Glyph';
import { Once } from '../Once';
import { useZh } from '../shell';
import { SMALL, useMedia } from '../useMedia';
import type { Level } from './address';
import { pct, SEAT_LINES, seatName, seatPercents, seatsOf, shade, spot, squaresOf } from './facts';
import type { Hero } from './types';

/** 统计页上反复用到的几种小图。旁边都写着数字，读屏软件只念数字，图不念。 */

/** 一行里最多画几格：窗口窄一些、手机上，一行放不下那么多。 */
export function useMost(wide: number, tight: number, phone: number): number {
  const small = useMedia(SMALL);
  const narrow = useMedia('(max-width: 1400px)');
  return small ? phone : narrow ? tight : wide;
}

/** 有多少：一格一格地数，最后一格按零头填一截。 */
export const Squares = memo(function Squares({ n, unit }: { n: number; unit: number }) {
  const { full, part } = squaresOf(n, unit);
  return (
    <span className="xst-squares" aria-hidden="true">
      {Array.from({ length: full }, (_, i) => <i key={i} />)}
      {part > 0 && <i data-part="" style={{ '--rest': `${part}%` } as CSSProperties} />}
    </span>
  );
});

/** 在一条线的什么位置，中间一条竖线是平均。few 的画成空心：样本太少，只能参考。 */
export function Track({ value, average, line, few }: { value: number | null; average: number | null; line: readonly [number, number]; few: boolean }) {
  return (
    <span className="xst-track" aria-hidden="true">
      {average !== null && <u style={{ left: `${spot(average, line)}%` }} />}
      {value !== null && <i data-few={few || undefined} style={{ left: `${spot(value, line)}%` }} />}
    </span>
  );
}

/** Track 上面的刻度：两头，和平均在哪儿。平均离哪一头太近，那一头就不写，免得叠在一起；手机上这一列窄，只写得下一头。 */
export function Axis({ average, line, told }: { average: number | null; line: readonly [number, number]; told: (value: number) => string }) {
  const zh = useZh();
  const small = useMedia(SMALL);
  const at = average === null ? 50 : spot(average, line);
  const [left, right] = average === null ? [true, true] : small ? [at > 50, at < 45] : [at > 22, at < 78];
  return (
    <span className="xst-axis" aria-hidden="true">
      <em style={{ left: 0 }}>{left && told(line[0])}</em>
      {average !== null && <em data-end={at < 12 ? 'left' : at > 88 ? 'right' : undefined} style={{ left: `${at}%` }}>{zh ? '平均' : 'Average'} {told(average)}</em>}
      <em style={{ left: '100%' }}>{right && told(line[1])}</em>
    </span>
  );
}

/** 一格是多少。 */
export function Key({ children }: { children: ReactNode }) {
  return <span className="xst-key"><i aria-hidden="true" />{children}</span>;
}

/** 列名，点了照这一列排；已经照它排着的，再点一下倒过来。 */
export function Order({ on, up, className = '', label, onPick, children }: { on: boolean; up: boolean; className?: string; label?: string; onPick: () => void; children: ReactNode }) {
  const zh = useZh();
  return (
    <Once className={`xst-order ${className}`} aria-pressed={on} data-up={(on && up) || undefined} onPick={onPick}>
      {label ? <><span aria-hidden="true">{children}</span><span className="xs-sr">{label}</span></> : children}
      {on && <span className="xs-sr">{zh ? `，${up ? '从低到高' : '从高到低'}` : `, ${up ? 'lowest first' : 'highest first'}`}</span>}
      <Mark name="down" />
    </Once>
  );
}

/** 难度画成骰子的点数，和首页的骰子是同一套：普通一点，极限五点。 */
const PIPS: Record<Level, readonly (readonly [number, number])[]> = {
  normal: [[12, 12]],
  hard: [[7, 7], [17, 17]],
  nightmare: [[6.5, 6.5], [12, 12], [17.5, 17.5]],
  crazy: [[7, 7], [17, 7], [7, 17], [17, 17]],
  extreme: [[6.5, 6.5], [17.5, 6.5], [12, 12], [6.5, 17.5], [17.5, 17.5]],
  unknown: [],
};

export const LevelTile = memo(function LevelTile({ level }: { level: Level }) {
  return (
    <span className="xs-tile xst-dice" data-level={level} aria-hidden="true">
      <svg viewBox="0 0 24 24">{PIPS[level].map(([x, y]) => <rect key={`${x},${y}`} x={x - 2.4} y={y - 2.4} width="4.8" height="4.8" rx="1.3" />)}</svg>
    </span>
  );
});

/** 四个位子各坐几成，坐得越多颜色越深。 */
export function SeatShares({ hero }: { hero: Hero }) {
  const zh = useZh();
  const seats = seatsOf(hero);
  const percents = seatPercents(seats);
  return (
    <ul className="xst-seats4">
      {seats.map(({ slot, share }, i) => (
        <li key={slot} data-heat={shade(share, SEAT_LINES)}><small>{seatName(String(slot) as '0', zh)}</small><b>{pct(percents[i])}</b></li>
      ))}
    </ul>
  );
}
