import { memo, useContext, useId, useSyncExternalStore, type CSSProperties } from 'react';
import { DarkContext } from '../shell';
import { cellAt, gifOf, pathsOf, type Picture, type Placed } from './draw';
import './figures.css';

/** 缩放网页、换到另一块屏幕，都会触发 resize。 */
function onZoom(changed: () => void) {
  window.addEventListener('resize', changed);
  return () => window.removeEventListener('resize', changed);
}
const dots = () => window.devicePixelRatio || 1;
/** 屏幕上的一个点有多宽，像素。小方格照它取整，每一格才一样宽。 */
export const useDot = () => 1 / useSyncExternalStore(onZoom, dots);

const made = new Map<Picture, [light?: string, dark?: string]>();
function sourceOf(picture: Picture, dark: boolean): string {
  const both = made.get(picture) ?? [];
  made.set(picture, both);
  return (both[dark ? 1 : 0] ??= gifOf(picture, dark));
}

/** 小图。多大由样式里的 --room 定，再按屏幕上的点取整，每一格才一样宽。 */
export const Small = memo(function Small({ picture }: { picture: Picture }) {
  const dark = useContext(DarkContext);
  const dot = useDot();
  return <img className="xsw-figure" src={sourceOf(picture, dark)} alt="" width={picture.side} height={picture.side} draggable={false} style={{ '--dot': `${dot}px` } as CSSProperties} />;
});

/** 放大成一格一格的，铺满深色的大方块。空着的格子也画出来。placed 换了才重画。 */
export const Big = memo(function Big({ placed, side }: { placed: readonly Placed[]; side: number }) {
  const cell = useId();
  return (
    <svg className="xsw-mosaic" viewBox={`0 0 ${side} ${side}`} aria-hidden="true">
      <pattern id={cell} width="1" height="1" patternUnits="userSpaceOnUse"><path d={cellAt(0, 0)} /></pattern>
      <rect width={side} height={side} fill={`url(#${cell})`} />
      {pathsOf(placed).map(([colour, path]) => <path key={colour} fill={`#${colour}`} d={path} />)}
    </svg>
  );
});
