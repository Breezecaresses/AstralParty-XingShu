import { useMemo } from 'react';
import { initialOf } from '../Avatar';
import { pictureOf, type Picture } from './draw';
import { Big, Small } from './Figure';
import rows from './maps.generated.json' with { type: 'json' };

/** 每张地图两幅：小方块上用的，和放大用的。同一张地图在不同玩法里编号不同，后三位一样。 */
const known = new Map<number, [small: Picture, big: Picture]>();
function picturesFor(arena: number) {
  const id = arena % 1000;
  const texts = (rows as Record<string, string[]>)[id];
  if (texts && !known.has(id)) known.set(id, [pictureOf(texts[0]), pictureOf(texts[1])]);
  return known.get(id);
}

/** 站在小方块上的地图。没有图的写名字的第一个字。 */
export function PlaceTile({ id, name }: { id: number; name: string }) {
  const pictures = picturesFor(id);
  return <span className="xs-tile xsw-stand" aria-hidden="true">{pictures ? <Small picture={pictures[0]} /> : initialOf(name)}</span>;
}

export function PlaceBig({ id, name }: { id: number; name: string }) {
  const picture = picturesFor(id)?.[1];
  const placed = useMemo(() => (picture ? [{ picture, x: 1, y: 1 }] : []), [picture]);
  if (!picture) return <span className="xs-glyph-char xs-serif">{initialOf(name)}</span>;
  return <Big placed={placed} side={picture.side + 2} />;
}
