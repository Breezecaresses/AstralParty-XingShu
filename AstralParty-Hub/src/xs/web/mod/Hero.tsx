import { useLayoutEffect, useRef, type CSSProperties, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { sanitizeWorkshopPlatforms } from '../../../shared/workshopClient';
import { Avatar } from '../Avatar';
import { useFlying } from '../flight';
import { ModArt } from '../mods/Face';
import { paintOf } from '../mods/types';
import type { WebMod } from '../mods/webMod';
import { straight, widthOf } from '../mods/words';
import { useZh } from '../shell';
import { oncePerPress } from '../twice';
import { isCalm } from '../useMedia';
import { placesOf } from './places';

/** 作者的主页。官方模组也有，是星枢官方那一页。 */
export const authorPath = ({ item }: WebMod) => `/author/${encodeURIComponent(item.authorKey || String(item.authorUid ?? '') || item.author)}`;

/** 中文补上句号；英文的弯撇号在宋体里占一整格，换成直的。 */
export const ended = (text: string, zh: boolean) => (!zh ? straight(text) : /[。！？!?…]$/u.test(text) ? text : `${text}。`);

/**
 * 最上面一屏：左边是名字、一句说明和按钮，右边是它的图——首页中间那颗骰子翻过来的那一面，大小、厚度都一样。
 * turned：是从别的介绍页换过来的，图翻一下；从首页来的由换页动画带过来，不翻。
 * cover：有封面，而且打得开。
 */
export function Hero({ mod, turned, cover, onCover, onFail, children }: {
  mod: WebMod;
  turned: boolean;
  cover: boolean;
  onCover: () => void;
  onFail: () => void;
  children: ReactNode;
}) {
  const zh = useZh();
  const { item } = mod;
  const flying = useFlying(mod.to);
  const art = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    if (turned && !isCalm()) art.current?.animate([{ transform: 'perspective(1100px) rotateY(-58deg) scale(.96)' }, {}], { duration: 190, easing: 'cubic-bezier(.2,0,0,1)' });
    // 只在刚换过来的时候翻一次。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const places = placesOf(sanitizeWorkshopPlatforms(item.platforms), zh);
  const facts = [
    [zh ? '版本' : 'Version', item.version?.replace(/^v(?=\d)/iu, '')],
    [zh ? '适配游戏' : 'Game', item.gameVersion],
    [zh ? '平台' : 'Works on', places],
    [zh ? '下载' : 'Downloads', zh ? `${mod.downloads.toLocaleString()} 次` : mod.downloads.toLocaleString()],
  ].filter(([, value]) => value);

  return (
    <header className="xsw-wrap xsd-hero" data-cover={cover || undefined} style={{ '--w': widthOf(mod.head).toFixed(2) } as CSSProperties}>
      <div className="xsd-told">
        <div className="xsd-names">
          <h1 className="xs-serif">{mod.head}</h1>
          {mod.sub && <p className="xsd-sub xs-serif">{mod.sub}</p>}
          <p className="xsd-by">
            <Link to={authorPath(mod)}><Avatar name={mod.author} url={item.authorAvatarUrl} />{mod.author}</Link>
            <span>{mod.kindName}</span>
          </p>
        </div>
        <div className="xsd-does">
          <p className="xsd-brief">{ended(mod.brief, zh)}</p>
          {children}
        </div>
        <dl className="xsd-facts">
          {facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}
        </dl>
      </div>
      <div ref={art} className="xsd-art" data-type={cover ? paintOf(mod.kind) : undefined} style={{ viewTransitionName: flying ? 'xsw-card' : undefined }}>
        <ModArt mod={mod} onFail={onFail} />
        {cover && <button type="button" aria-label={zh ? '看封面大图' : 'View the cover'} onKeyDown={oncePerPress} onClick={onCover} />}
      </div>
    </header>
  );
}
