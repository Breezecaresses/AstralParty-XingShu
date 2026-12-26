import { memo, type CSSProperties, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { useFlying } from '../../flight';
import { ModFace } from '../../mods/Face';
import { paintOf } from '../../mods/types';
import type { WebMod } from '../../mods/webMod';
import { Shape } from '../../shapes';
import { useShell, useZh } from '../../shell';
import { lookAt } from '../kept';
import { CORNERS, type Corner } from './corners';
import type { DeskStore } from './desk';
import { useDesk } from './useDesk';

const Name = ({ lines }: { lines: readonly string[] }) => <span className="nm">{lines.map((line) => <b key={line}>{line}</b>)}</span>;

const ModTile = ({ mod }: { mod: WebMod }) => <><ModFace mod={mod} /><Name lines={mod.tile} /></>;
const CornerTile = ({ corner, zh }: { corner: Corner; zh: boolean }) => <><Shape paths={corner.glyph} /><Name lines={corner.name[zh ? 0 : 1].split('|')} /></>;

/**
 * 圈上的一格。它在哪、看不看得见、能不能用 Tab 停到，都由 desk.ts 直接写在元素上，这里不要再给它写 style；
 * 颜色写在里面那一层（.in）上：外层一直在动，写在外层会让浏览器每一帧都重算里面的样式。
 */
export const Tile = memo(function Tile({ mod, k }: { mod: WebMod; k: number }) {
  const zh = useZh();
  return (
    <Link
      {...lookAt(mod, 'board')}
      className="xsb-sq"
      data-m={k}
      tabIndex={-1}
      draggable={false}
      aria-label={`${mod.name}${zh ? '：' : ': '}${mod.brief}`}
    >
      <span className="in" data-type={paintOf(mod.kind)}><ModTile mod={mod} /></span>
    </Link>
  );
});

/** 四个角上的牌子，不跟着转。 */
export const CornerSquare = memo(function CornerSquare({ c, x, y }: { c: number; x: number; y: number }) {
  const zh = useZh();
  const { openDownload } = useShell();
  const corner = CORNERS[c];
  const rest = { className: 'xsb-sq xsb-corner', 'data-c': c, style: { transform: `translate(${x}px, ${y}px)` } as CSSProperties };
  const face = <span className="in"><CornerTile corner={corner} zh={zh} /></span>;
  return corner.to ? <Link {...rest} to={corner.to} draggable={false}>{face}</Link> : <button type="button" {...rest} onClick={openDownload}>{face}</button>;
});

/**
 * 粉色那一块：盖在正说着的那一格上，写的和那一格一样。位置和样子（实心、空框）由 desk.ts 管。
 * 点开介绍页时，它飞到那一页最上面那一行里；返回时再飞回来。
 */
export function Piece({ store, mods, at }: { store: DeskStore; mods: readonly WebMod[]; at: RefObject<HTMLDivElement | null> }) {
  const zh = useZh();
  const hot = useDesk(store, 'hot');
  const mod = hot !== null && hot >= 0 ? mods[hot] : undefined;
  const flying = useFlying(mod?.to ?? '', 'board');
  return (
    <div ref={at} className="xsb-piece hollow" aria-hidden="true">
      <span className="in" style={{ viewTransitionName: flying ? 'xsw-piece' : undefined }}>{mod ? <ModTile mod={mod} /> : hot !== null && hot < 0 && <CornerTile corner={CORNERS[~hot]} zh={zh} />}</span>
      <span className="fr" />
    </div>
  );
}
