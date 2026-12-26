import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react';
import { workshopAssetUrl, type WorkshopModItem } from '../../../shared/workshopClient';
import { Mark } from '../../launcher/Glyph';
import { Shape } from '../shapes';
import { useZh } from '../shell';
import { notYet, oncePerPress } from '../twice';
import { isCalm } from '../useMedia';
import { siteName, videoOf } from './video';

const PLAY = ['M7 3.9a1.6 1.6 0 0 1 2.43-1.37l12.1 7.6a1.6 1.6 0 0 1 0 2.72L9.43 20.5A1.6 1.6 0 0 1 7 19.1z'];

export interface Picture {
  src: string;
  caption: string;
}

/** 作者放的截图。 */
export const picturesOf = (item?: WorkshopModItem | null): Picture[] =>
  (item?.gallery ?? []).map((image) => ({ src: workshopAssetUrl(image.url), caption: image.caption?.trim() ?? '' })).filter((picture) => picture.src);

/** 看大图。左右键、按钮、手指都能翻；点图片外面或者按 Esc 关掉。 */
export function Viewer({ pictures, start, onClose }: { pictures: readonly Picture[]; start: number; onClose: () => void }) {
  const zh = useZh();
  const dialog = useRef<HTMLDialogElement>(null);
  const strip = useRef<HTMLUListElement>(null);
  const shut = useRef<HTMLButtonElement>(null);
  const [at, setAt] = useState(start);
  /** 正要去哪一张。画面还在滑的时候又按了一下，要从这一张接着数。 */
  const aim = useRef(start);
  const settled = useRef(0);
  /** 手指把图放大了：这时拖动是在图里看别处，不翻页。 */
  const [zoomed, setZoomed] = useState(false);
  const opened = useRef(0);

  const show = (to: number, smooth: boolean) => strip.current?.children[to]?.scrollIntoView({ block: 'nearest', inline: 'center', behavior: smooth && !isCalm() ? 'smooth' : 'auto' });

  // 要在它离开页面之前关掉，浏览器才会把焦点还给点开它的那张图。
  useLayoutEffect(() => {
    const el = dialog.current;
    if (!el || el.open) return undefined;
    opened.current = performance.now();
    if (typeof el.showModal === 'function') el.showModal();
    else el.setAttribute('open', '');
    shut.current?.focus({ preventScroll: true });
    show(start, false);
    return () => {
      window.clearTimeout(settled.current);
      if (el.open && typeof el.close === 'function') el.close();
    };
    // 只在打开时跳到点的那张，之后由翻页自己管。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    const view = window.visualViewport;
    if (!view) return undefined;
    const look = () => setZoomed(view.scale > 1.01);
    view.addEventListener('resize', look);
    return () => view.removeEventListener('resize', look);
  }, []);

  const go = (by: number) => {
    aim.current = Math.min(pictures.length - 1, Math.max(0, aim.current + by));
    show(aim.current, true);
  };
  const onKeyDown = (event: KeyboardEvent) => {
    // 不认识 dialog 的旧浏览器，Esc 要自己管。
    if (event.key === 'Escape' && !('showModal' in event.currentTarget)) onClose();
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
    event.preventDefault();
    go(event.key === 'ArrowLeft' ? -1 : 1);
  };

  return (
    <dialog
      ref={dialog}
      className="xs-portal xsd-viewer"
      data-xs-scheme="dark"
      aria-label={zh ? '看大图' : 'Picture viewer'}
      onClickCapture={(event) => notYet(event, opened.current)}
      onKeyDown={onKeyDown}
      onCancel={(event) => {
        event.preventDefault();
        onClose();
      }}
    >
      <ul
        ref={strip}
        data-zoomed={zoomed || undefined}
        onScroll={(event) => {
          const { scrollLeft, clientWidth } = event.currentTarget;
          const now = Math.round(scrollLeft / Math.max(1, clientWidth));
          setAt(now);
          // 停下来以后，就从停住的这一张数起：可能是用手指滑过来的。
          window.clearTimeout(settled.current);
          settled.current = window.setTimeout(() => {
            aim.current = now;
          }, 160);
        }}
      >
        {pictures.map((picture, i) => (
          <li key={picture.src} aria-hidden={i !== at} onClick={(event) => event.target === event.currentTarget && onClose()}>
            <img src={picture.src} alt={picture.caption || (zh ? `第 ${i + 1} 张` : `Picture ${i + 1}`)} loading={Math.abs(i - start) < 2 ? 'eager' : 'lazy'} />
          </li>
        ))}
      </ul>
      <footer>
        <p>{pictures[at]?.caption}</p>
        {pictures.length > 1 && (
          <div>
            <button type="button" className="xsw-icon-btn" onClick={() => go(-1)} aria-disabled={at === 0 || undefined} aria-label={zh ? '上一张' : 'Previous'}><Mark name="back" /></button>
            <span aria-live="polite">{at + 1} / {pictures.length}</span>
            <button type="button" className="xsw-icon-btn" onClick={() => go(1)} aria-disabled={at === pictures.length - 1 || undefined} aria-label={zh ? '下一张' : 'Next'}><Mark name="go" /></button>
          </div>
        )}
        <button ref={shut} type="button" className="xs-btn xs-btn--outline" onKeyDown={oncePerPress} onClick={onClose}>{zh ? '关闭' : 'Close'}</button>
      </footer>
    </dialog>
  );
}

/** 作者放的截图和演示视频。读不到的不留空框。 */
export function Shots({ pictures, video: address, onOpen, onFail }: { pictures: readonly Picture[]; video?: string | null; onOpen: (at: number) => void; onFail: (src: string) => void }) {
  const zh = useZh();
  const [playing, setPlaying] = useState(false);
  const player = useRef<HTMLIFrameElement>(null);
  // 播放的按钮换成了播放器，焦点也跟过去，接着就能用键盘暂停。
  useEffect(() => {
    if (playing) player.current?.focus({ preventScroll: true });
  }, [playing]);

  const video = videoOf(address);
  const site = video ? siteName(video.site, zh) : '';
  const count = pictures.length + (video ? 1 : 0);
  if (!count) return null;
  return (
    <section id="shots" className="xsd-part" aria-label={zh ? '截图' : 'Screenshots'}>
      {video && playing && video.play && (
        <div className="xsd-video">
          {/* YouTube 不知道是哪个网站在放，就不给放；B 站不需要知道。 */}
          <iframe ref={player} src={video.play} title={zh ? '演示视频' : 'Demo video'} allow="autoplay; fullscreen; picture-in-picture" allowFullScreen referrerPolicy={video.site === 'YouTube' ? 'strict-origin-when-cross-origin' : 'no-referrer'} sandbox="allow-scripts allow-same-origin allow-popups allow-presentation" />
          <a className="xs-link" href={video.open} target="_blank" rel="noreferrer nofollow ugc">{zh ? `在 ${site}${/\w$/u.test(site) ? ' ' : ''}打开` : `Open on ${site}`}<Mark name="out" /></a>
        </div>
      )}
      <ul className="xsd-shots" data-count={Math.min(count, 5)}>
        {video && !playing && (
          <li className="xsd-play">
            {video.play ? (
              <button type="button" onClick={() => setPlaying(true)}><Shape paths={PLAY} />{zh ? '播放演示视频' : 'Play the demo'}<small>{site}</small></button>
            ) : (
              <a href={video.open} target="_blank" rel="noreferrer nofollow ugc"><Shape paths={PLAY} />{zh ? '去看演示视频' : 'Watch the demo'}<small>{site}</small></a>
            )}
          </li>
        )}
        {pictures.map((picture, i) => (
          <li key={picture.src}>
            <button type="button" onKeyDown={oncePerPress} onClick={() => onOpen(i)} title={picture.caption || undefined} aria-label={zh ? `看大图：${picture.caption || `第 ${i + 1} 张截图`}` : `View: ${picture.caption || `screenshot ${i + 1}`}`}>
              <img src={picture.src} alt="" loading="lazy" decoding="async" onError={() => onFail(picture.src)} />
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}
