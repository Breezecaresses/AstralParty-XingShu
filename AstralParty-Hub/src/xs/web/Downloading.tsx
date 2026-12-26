import { useEffect, useLayoutEffect, useRef } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useScheme } from '../scheme';
import { cancelDownload, failedText, forgetDownload, howToInstall, startDownload, useDownloads } from './downloads';
import { useCame, type Came } from './mod/came';
import { isHome } from './places';
import { useZh } from './shell';
import { oncePerPress } from './twice';

/** 下载好了的提示停多久；到时候鼠标或者键盘还停在上面，就过一会儿再看。没有下载成功的一直留着，等人看过再关。 */
const STAY = 12_000;
const AGAIN = 3_000;
/** 在介绍页上，结果出来至少这么久才算看到了。 */
const SEEN = 1_500;

/**
 * 右下角：正在下载什么，下载得怎么样。
 * 只在离开了那个模组的介绍页以后出现；在介绍页上，按钮自己就是进度，结果也写在按钮下面。
 */
export function Downloading() {
  const zh = useZh();
  const { scheme } = useScheme();
  const { pathname, search } = useLocation();
  const { file, percent, last } = useDownloads();
  const { stay, next } = useCame();
  const box = useRef<HTMLElement>(null);
  const byKeyboard = useRef(false);
  const one = file ?? last?.file;
  const same = Boolean(one) && [one?.to, `/mod/${encodeURIComponent(one?.modId ?? '')}`].includes(pathname);
  // 作者管理这个模组的那一屏也是这个地址，但上面没有下载按钮。
  const here = same && new URLSearchParams(search).get('tab') !== 'settings';
  // 点回那个模组以后，“首页”照样退回原来那一条，搜索和位置都还在。
  const from: Came | undefined = same ? stay : pathname.startsWith('/mod/') ? next : isHome(pathname) ? { from: 'board' } : undefined;

  // 在介绍页上已经看到结果的，换页以后不再说一遍。
  useEffect(() => {
    if (!last || !here) return;
    const since = performance.now();
    return () => { if (performance.now() - since > SEEN) forgetDownload(last); };
  }, [last, here]);

  useEffect(() => {
    if (!last?.ok || here) return;
    let timer = window.setTimeout(function close() {
      if (box.current?.matches(':hover') || box.current?.contains(document.activeElement)) timer = window.setTimeout(close, AGAIN);
      else forgetDownload(last);
    }, STAY);
    return () => window.clearTimeout(timer);
  }, [last, here]);

  // 用键盘点了“再下载一次”，那个按钮就没有了：接着停在“取消”上。
  useLayoutEffect(() => {
    if (file && byKeyboard.current) box.current?.querySelector('button')?.focus();
    byKeyboard.current = false;
  }, [file]);

  const failed = last && !last.ok ? failedText(last.error, zh) : '';
  const done = last?.ok ? (last.file.review ? (zh ? '待审核的文件已下载。' : 'Downloaded for review.') : `${zh ? '已下载。' : 'Downloaded. '}${howToInstall(last.file.device, zh)}`) : '';
  // 读给读屏软件听的只有这一处，在介绍页上也由它来说：这一行一直在页面上，后写进去的话才会被念出来。
  const told = !one ? '' : `${one.modName} ${file ? (zh ? '正在下载' : 'is downloading') : failed || done}`;
  const again = (keyboard: boolean) => {
    if (!one) return;
    byKeyboard.current = keyboard;
    void startDownload(one);
  };

  return (
    <>
      <p className="xs-sr" role="status">{told}</p>
      {/* 在介绍页上，按钮自己就是进度，但读屏软件念不到：放一份只给它看的，想听时自己来听。 */}
      {file && here && <span className="xs-sr" role="progressbar" aria-label={zh ? '下载进度' : 'Download progress'} aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent ?? undefined} />}
      {one && !here && (
        <aside ref={box} className="xs-portal xsw-notice xsw-loading" data-xs-scheme={scheme} aria-label={zh ? '下载' : 'Download'}>
          <Link className="xsw-loading-name" to={one.to} state={from}>{one.modName}</Link>
          {file ? (
            <>
              <span className="xsw-loading-n">{percent === null ? (zh ? '正在连接' : 'Connecting') : `${percent}%`}</span>
              <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onKeyDown={oncePerPress} onClick={cancelDownload}>{zh ? '取消' : 'Cancel'}</button>
              <span
                className="xsw-loading-bar"
                role="progressbar"
                aria-label={zh ? '下载进度' : 'Download progress'}
                aria-valuemin={0}
                aria-valuemax={100}
                aria-valuenow={percent ?? undefined}
              >
                <i style={{ transform: `scaleX(${(percent ?? 0) / 100})` }} />
              </span>
            </>
          ) : (
            <>
              <p>{failed || done}</p>
              <div className="xsw-notice-acts">
                {failed && <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={(event) => again(event.detail === 0)}>{zh ? '再下载一次' : 'Try again'}</button>}
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => forgetDownload()}>{zh ? '关闭' : 'Close'}</button>
              </div>
            </>
          )}
        </aside>
      )}
    </>
  );
}
