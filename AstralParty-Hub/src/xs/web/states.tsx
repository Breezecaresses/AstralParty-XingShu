import { useEffect, useState, type ReactNode } from 'react';
import { isRouteErrorResponse, Link, useLocation, useRouteError } from 'react-router-dom';
import { isOld } from '../../app/missed';
import { Page } from './Page';
import { useZh } from './shell';

/** 一整页只说一件事：标题一句话，下面怎么办。旁边是一格空着的棋盘格。 */
export function Notice({ title, text, children }: { title: string; text?: ReactNode; children?: ReactNode }) {
  return (
    <div className="xsw-empty">
      <span className="xsw-empty-cell" aria-hidden="true" />
      <h1 className="xs-serif">{title}</h1>
      {text && <p>{text}</p>}
      {children && <div className="xsw-acts">{children}</div>}
    </div>
  );
}

export function NotFound() {
  const zh = useZh();
  return (
    <Page title={zh ? '找不到这一页' : 'Page not found'}>
      <Notice
        title={zh ? '这一格是空的。' : 'Nothing on this square.'}
        text={zh ? '地址可能写错了，或者这一页已经不在了。' : 'The address may be wrong, or the page is gone.'}
      >
        <Link className="xs-btn xs-btn--primary" to="/dashboard">{zh ? '回到首页' : 'Back to the start'}</Link>
      </Notice>
    </Page>
  );
}

/** 页面没载入完就断了：多半是网断了，或者网站刚更新过、旧文件已经换掉。重新载入都能解决。 */
export function PageFailure() {
  const zh = useZh();
  const error = useRouteError();
  const at = useLocation();
  const missing = isRouteErrorResponse(error) && error.status === 404;
  // 明知道断着网就不重新载入：那样连下面的说明也看不到，只剩浏览器自己的“无法访问”。
  const old = !missing && isOld(error, at) && navigator.onLine;
  /** 正在重新载入。文件还在下载时，浏览器会先问要不要离开；选了留下的，过一会儿看得到下面的说明和按钮。 */
  const [waiting, setWaiting] = useState(old);
  useEffect(() => {
    setWaiting(old);
    if (!old) return undefined;
    window.location.reload();
    const timer = window.setTimeout(() => setWaiting(false), 1500);
    return () => window.clearTimeout(timer);
  }, [old, at]);
  if (missing) return <NotFound />;
  if (waiting) return <PageLoading />;
  return (
    <Page title={zh ? '页面没有载入完' : 'This page did not load'}>
      <Notice
        title={zh ? '这一页没有载入完。' : 'This page did not load.'}
        text={zh ? '请检查网络连接，然后重新载入。网站刚更新过时也会这样，重新载入即可。' : 'Check your connection, then reload. This also happens right after the site is updated; reloading fixes it.'}
      >
        <button type="button" className="xs-btn xs-btn--primary" onClick={() => window.location.reload()}>{zh ? '重新载入' : 'Reload'}</button>
        <Link className="xs-btn xs-btn--outline" to="/dashboard" reloadDocument>{zh ? '回到首页' : 'Back to the start'}</Link>
      </Notice>
    </Page>
  );
}

/** 第一次打开、页面代码还在路上时。 */
export function PageLoading() {
  const zh = useZh();
  return <p className="xsw-first-load" role="status">{zh ? '正在载入…' : 'Loading…'}</p>;
}
