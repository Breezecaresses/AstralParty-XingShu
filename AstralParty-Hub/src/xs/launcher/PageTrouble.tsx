import { invoke } from '@tauri-apps/api/core';
import { Link, useLocation, useRouteError } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { openExternalUrl } from '../../shared/runtime';
import { useScheme } from '../scheme';
import { feedbackDesk } from './feedback/feedbackDesk';
import { CopyButton } from './HelpBlock';
import { feedbackUrl } from './help';
import { WEB_BASE_URL } from './useHomeStats';
import { useLauncherVersion } from './useVersions';

/** 报错原文，给反馈问题的人看。 */
function said(error: unknown): string {
  if (error instanceof Error) return `${error.name}: ${error.message}`;
  if (error && typeof error === 'object' && 'status' in error) {
    const { status, statusText } = error as { status?: unknown; statusText?: unknown };
    return [status, statusText].filter(Boolean).join(' ');
  }
  return typeof error === 'string' ? error : '';
}

/**
 * 某一页出错时，只把那一页换成这个：顶栏和启动栏还在，别的页面能去，游戏能启动。
 * 没有它，整个窗口会变成一页英文报错，连关闭按钮都没有。
 * shell 是外壳自己出错时用的：顶栏也没了，所以自带一条能拖动窗口的边和“退出星枢”。
 */
export function PageTrouble({ shell = false }: { shell?: boolean }) {
  const zh = useTranslation().locale === 'zh-CN';
  const { scheme } = useScheme();
  const { pathname } = useLocation();
  const detail = said(useRouteError());
  const version = useLauncherVersion();
  const report = () => {
    const seed = { mod: 'system.launcher', kind: 'crash', platform: 'pc' } as const;
    // 外壳出错时小猫和面板也没了，改到浏览器里写。
    if (shell) void openExternalUrl(feedbackUrl(WEB_BASE_URL, { ...seed, version: version && `v${version}` }));
    else feedbackDesk.open(seed);
  };

  const body = (
    <div className="xs-page">
      <div className="xs-page-main">
        <div className="xs-look-head">
          <h1 className="xs-h-page">
            {shell ? (zh ? '星枢的界面出错了。' : 'XingShu ran into a problem.') : zh ? '这一页出错了。' : 'This page ran into a problem.'}
          </h1>
          <p className="xs-muted">
            {shell
              ? zh
                ? '请重新载入。如果仍然出错，请退出星枢，再重新打开。'
                : 'Reload it. If that does not help, quit XingShu and open it again.'
              : zh
                ? '请重新载入。如果仍然出错，可以先使用其他页面。'
                : 'Reload it. If that does not help, the other pages still work.'}
          </p>
          <div className="xs-look-actions">
            <button type="button" className="xs-btn xs-btn--primary" onClick={() => window.location.reload()}>
              {zh ? '重新载入' : 'Reload'}
            </button>
            {shell ? (
              <button type="button" className="xs-btn xs-btn--outline" onClick={() => void invoke('quit_hub_app').catch(() => window.close())}>
                {zh ? '退出星枢' : 'Quit XingShu'}
              </button>
            ) : (
              pathname !== '/dashboard' && (
                <Link className="xs-btn xs-btn--outline" to="/dashboard">
                  {zh ? '返回主页' : 'Go to Home'}
                </Link>
              )
            )}
            <button type="button" className="xs-btn xs-btn--quiet" onClick={report}>
              {zh ? '写反馈' : 'Report it'}
            </button>
          </div>
        </div>
        {detail && (
          <details className="xs-fold">
            <summary>{zh ? '报错原文，反馈问题时请附上' : 'Error text, to include when you report this'}</summary>
            <p className="xs-look-file">{detail}</p>
            <CopyButton zh={zh} className="xs-btn xs-btn--outline xs-btn--sm" text={`${detail}\n${pathname}\n${zh ? '启动器' : 'Launcher'} ${version || '?'}`} words={zh ? '复制报错' : 'Copy the error'} />
          </details>
        )}
      </div>
    </div>
  );

  if (!shell) return body;
  return (
    <div className="xs-root xs-shell xs-stage-ready" data-xs-scheme={scheme}>
      <div className="xs-shell-stage">
        <header className="xs-topbar" data-tauri-drag-region />
        <main className="xs-shell-content">{body}</main>
      </div>
    </div>
  );
}
