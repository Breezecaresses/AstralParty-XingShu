import { useLayoutEffect, useRef, useState } from 'react';
import { ModGlyph } from '../../launcher/Glyph';
import { Shape, SHAPES } from '../shapes';
import type { WebMod } from './webMod';

/** 启动器那套图形里还没有的几个官方模组。 */
const NEWER = new Map<string, readonly string[]>([
  ['xingshu.launcher.room-record-helper', SHAPES.door],
  ['xingshu.launcher.popup-skip-boost', SHAPES.skips],
]);

/** 一个模组的图形：官方的各有一个，社区的写名字的第一个字。颜色和大小由放它的地方定。 */
export function ModFace({ mod }: { mod: WebMod }) {
  const newer = NEWER.get(mod.id);
  return newer ? <Shape paths={newer} /> : <ModGlyph id={mod.id} name={mod.tile.join('')} />;
}

/**
 * 封面要从网上取，慢的时候两三秒：取好、解码完才盖上去，之前先看到这个模组自己的大字和颜色，不会空着一块，也不会只露半张。
 * 有的封面是透明底，盖上去以后，垫在下面的大字由样式藏起来。
 */
export function Cover({ src, onFail }: { src: string; onFail?: () => void }) {
  const image = useRef<HTMLImageElement>(null);
  const [ready, setReady] = useState(false);
  useLayoutEffect(() => {
    const el = image.current;
    if (!el) return undefined;
    let gone = false;
    const show = () => {
      if (!gone) setReady(true);
    };
    if (el.complete && el.naturalWidth) show();
    else el.decode().then(show, () => {});
    return () => {
      gone = true;
    };
  }, []);
  return <img ref={image} className="xsw-cover" data-ready={ready || undefined} src={src} alt="" draggable={false} onError={onFail} />;
}

/** 大方块里的内容：作者传了封面就放封面，没有的放图形。封面读不到时叫一声 onFail，看到的还是图形。 */
export function ModArt({ mod, onFail }: { mod: WebMod; onFail?: () => void }) {
  return (
    <>
      {mod.cover && <Cover key={mod.cover} src={mod.cover} onFail={onFail} />}
      <ModFace mod={mod} />
    </>
  );
}

export { warmCovers, warmLetters } from './warm';
