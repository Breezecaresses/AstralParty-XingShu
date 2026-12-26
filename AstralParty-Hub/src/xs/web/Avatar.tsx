import { useState } from 'react';
import { workshopAssetUrl } from '../../shared/workshopClient';

/** 名字的第一个字，代替没有的头像。 */
export const initialOf = (name: string) => Array.from(name.trim())[0] ?? '星';

/** 小头像：一个方块。没有传过、还没取到、读不出来的时候，写名字的第一个字。 */
export function Avatar({ name, url, size, lazy = false }: { name: string; url?: string | null; size?: number; lazy?: boolean }) {
  const src = url ? workshopAssetUrl(url) : '';
  // 记的是地址，不是“好了没有”：换了头像要重新算。
  const [got, setGot] = useState('');
  const [broken, setBroken] = useState('');
  const shown = src !== '' && got === src;
  return (
    <span className="xsw-avatar" style={size ? { width: size, height: size, fontSize: Math.round(size * 0.48) } : undefined} aria-hidden="true">
      {!shown && initialOf(name)}
      {src && broken !== src && (
        <img src={src} alt="" loading={lazy ? 'lazy' : undefined} data-ready={shown || undefined} onLoad={() => setGot(src)} onError={() => setBroken(src)} />
      )}
    </span>
  );
}
