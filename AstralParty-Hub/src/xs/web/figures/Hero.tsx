import { useMemo } from 'react';
import { initialOf } from '../Avatar';
import { Big, Small } from './Figure';
import { heroPicture } from './heroes';

/** 一个角色的小人。游戏刚出的角色这里还没有，先写名字的第一个字。 */
export function Hero({ id, name }: { id: number; name: string }) {
  const picture = heroPicture(id);
  return picture ? <Small picture={picture} /> : <b className="xs-serif">{initialOf(name)}</b>;
}

/** 站在小方块上的角色。名字写在旁边，这里不念。 */
export function HeroTile({ id, name, className = '' }: { id: number; name: string; className?: string }) {
  return <span className={`xs-tile xsw-stand ${className}`} aria-hidden="true"><Hero id={id} name={name} /></span>;
}

/** 大方块里的角色：一个站在正中，两个就一前一后。 */
export function HeroBig({ heroes }: { heroes: readonly { id: number; name: string }[] }) {
  const ids = heroes.map(({ id }) => id).join();
  const placed = useMemo(() => {
    const pictures = ids.split(',').flatMap((id) => heroPicture(Number(id)) ?? []);
    return pictures.length > 1 ? pictures.map((picture, i) => ({ picture, x: 1 + i * 9, y: 2 + i * 8 })) : pictures.map((picture) => ({ picture, x: 1, y: 1 }));
  }, [ids]);
  if (placed.length < heroes.length) return <span className="xs-glyph-char xs-serif">{initialOf(heroes[0].name)}</span>;
  return <Big placed={placed} side={placed.length > 1 ? 27 : 18} />;
}
