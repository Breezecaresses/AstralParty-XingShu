import React, { useEffect, useState } from 'react';
import { getCurrentWindow } from '@tauri-apps/api/window';
import { Copy, Minus, Square, X } from 'lucide-react';
import { Link, NavLink, useLocation, useNavigate } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import {
  logoutPlatformAccount,
  openCreateProjectModal,
  openPlatformAuthModal,
  platformAvatarUrl,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import { isTauriRuntime } from '../../shared/runtime';
import { CodeConfirm } from './CodeConfirm';
import { counted } from './counted';
import { Mark } from './Glyph';
import { useMenu } from './menu';
import { resolveRouteMeta, type TabKey } from './routeMeta';
import { forwardWheel, useMouseBack, useOpenLayer, useTrail } from './trail';

/** 标志：深色方块里一颗黄色四角星。 */
export function XsMark({ size = 30 }: { size?: number }) {
  return (
    <span className="xs-mark" style={{ width: size, height: size }} aria-hidden="true">
      <svg width={size * 0.54} height={size * 0.54} viewBox="0 0 24 24">
        <path d="M12 2l2.6 7.4L22 12l-7.4 2.6L12 22l-2.6-7.4L2 12l7.4-2.6z" fill="currentColor" />
      </svg>
    </span>
  );
}

/** 头像读不出来时写名字的第一个字，不留一个破图。 */
function AccountAvatar({ name, avatarUrl }: { name: string; avatarUrl?: string | null }) {
  const url = platformAvatarUrl(avatarUrl);
  const [broken, setBroken] = useState('');
  if (url && url !== broken) return <img className="xs-avatar" src={url} alt="" onError={() => setBroken(url)} />;
  return (
    <span className="xs-avatar" aria-hidden="true">
      {Array.from(name.trim())[0] ?? '星'}
    </span>
  );
}

const NAV: Array<{ key: TabKey; to: string; zh: string; en: string }> = [
  { key: 'home', to: '/dashboard', zh: '主页', en: 'Home' },
  { key: 'mods', to: '/extensions/launcher', zh: '模组', en: 'Mods' },
  { key: 'data', to: '/data', zh: '数据', en: 'Data' },
  { key: 'tools', to: '/tools', zh: '工具与记录', en: 'Tools & records' },
];

/** 上次关掉启动器时，窗口是不是最大化的。大小和位置记不了：前端没有改它们的权限。 */
const MAXIMIZED_KEY = 'xingshu.window.maximized';
let windowRestored = false;

function wasMaximized(): boolean {
  try {
    return localStorage.getItem(MAXIMIZED_KEY) === '1';
  } catch {
    return false;
  }
}

function keepMaximized(on: boolean): void {
  try {
    if (on) localStorage.setItem(MAXIMIZED_KEY, '1');
    else localStorage.removeItem(MAXIMIZED_KEY);
  } catch {
    // 存不了时，下次照默认大小打开。
  }
}

/**
 * 顶栏：标志、四个去处、设置、账号。窗口没有系统标题栏，所以拖动窗口和最小化、关闭也在这里。
 * 二级页面在左上角的留白里多一个返回键，页面名字跟在导航后面，标志和导航都不挪位置。
 */
export function TopBar() {
  const zh = useTranslation().locale === 'zh-CN';
  const { pathname, search } = useLocation();
  const navigate = useNavigate();
  const { user, gameBindings, loaded, recoveryPending } = usePlatformAccount();
  const recovering = !user && (!loaded || recoveryPending);
  const recoverWords = recoveryPending ? (zh ? '登录未恢复' : 'Sign-in failed') : zh ? '正在恢复登录…' : 'Signing in…';
  const { tab, subPage } = resolveRouteMeta(pathname, search);
  // 返回键回到进来的那一页；直接打开、没有来路的，回固定的上一级。
  const trail = useTrail();
  // 页面里又打开了一层时，返回键先关掉它。
  const layer = useOpenLayer();
  useMouseBack();
  const back = !subPage
    ? null
    : trail
      ? { to: trail.to, label: zh ? trail.zh : trail.en, state: trail.state }
      : { to: subPage.backTo, label: zh ? subPage.backZh : subPage.backEn, state: null };

  const [maximized, setMaximized] = useState(false);
  const menu = useMenu();
  const { setOpen: setMenuOpen } = menu;

  useEffect(() => {
    if (!isTauriRuntime()) return;
    let disposed = false;
    let unlisten: undefined | (() => void);
    try {
      const appWindow = getCurrentWindow();
      const sync = async () => {
        const [value, minimized] = await Promise.all([appWindow.isMaximized(), appWindow.isMinimized()]);
        // 最小化的时候系统也说“没有最大化”，那不是玩家选的，不记。
        if (disposed || minimized || typeof value !== 'boolean') return;
        setMaximized(value);
        keepMaximized(value);
      };
      // 上次是最大化着用的，这次打开也最大化。开屏时主窗口还没显示，这时设好，显示出来直接就是大的。
      const restore = async () => {
        if (windowRestored) return;
        windowRestored = true;
        if (wasMaximized() && (await appWindow.isMaximized()) === false) await appWindow.toggleMaximize();
      };
      const quietly = () => {};
      void restore().catch(quietly).then(sync).catch(quietly);
      void appWindow
        .onResized(() => void sync().catch(quietly))
        .then((stop) => {
          if (disposed) stop();
          else unlisten = stop;
        })
        .catch(quietly);
    } catch {
      // 浏览器预览里没有窗口接口。
    }
    return () => {
      disposed = true;
      unlisten?.();
    };
  }, []);

  useEffect(() => {
    setMenuOpen(false);
  }, [setMenuOpen, pathname, user?.id]);

  // 读屏软件照这个选发音，样式里的 :lang(en) 也照它。
  useEffect(() => {
    document.documentElement.lang = zh ? 'zh-CN' : 'en';
  }, [zh]);

  /** 点了账号菜单里的一项：先收起菜单，再去做。 */
  const choose = (act: () => void) => () => {
    menu.close();
    act();
  };

  const runWindowAction = (action: 'minimize' | 'toggleMaximize' | 'close') => {
    if (!isTauriRuntime()) return;
    try {
      const appWindow = getCurrentWindow();
      const fn = appWindow?.[action];
      if (typeof fn !== 'function') return;
      Promise.resolve(fn.call(appWindow))
        .then(() => (action === 'toggleMaximize' ? appWindow.isMaximized() : undefined))
        .then((value) => {
          if (typeof value === 'boolean') setMaximized(value);
        })
        .catch(() => {});
    } catch {
      // 浏览器预览里没有窗口接口。
    }
  };

  // 按住顶栏的空白处拖动窗口，双击最大化。
  const handleHeaderMouseDown = (event: React.MouseEvent<HTMLElement>) => {
    if (event.button !== 0) return;
    const target = event.target as Element | null;
    if (target?.closest('button, a, input, select, textarea, [role="button"], [role="dialog"], [role="menu"], [data-no-drag]')) return;
    event.preventDefault();
    // Tauri 自带的脚本也在 document 上听这里的按下和双击。不拦住，双击一次会切换两回，窗口又变回原来的大小。
    event.stopPropagation();
    if (!isTauriRuntime()) return;
    try {
      const appWindow = getCurrentWindow();
      if (event.detail === 2) Promise.resolve(appWindow.toggleMaximize()).catch(() => {});
      else Promise.resolve(appWindow.startDragging()).catch(() => {});
    } catch {
      // 同上。
    }
  };

  return (
    <>
    <header className="xs-topbar" data-tauri-drag-region onMouseDown={handleHeaderMouseDown} onWheel={forwardWheel}>
      {/* 返回键放在窗口最左上角的留白里：大家都在这儿找“返回”，而且标志和导航不用给它让位置。 */}
      {layer && (
        <button type="button" className="xs-back" aria-label={zh ? layer.zh : layer.en} title={zh ? layer.zh : layer.en} onClick={layer.close}>
          <Mark name="back" />
        </button>
      )}
      {back && !layer && (
        <Link className="xs-back" to={back.to} state={{ ...(back.state as object | null), xsReturn: true }} aria-label={back.label} title={back.label}>
          <Mark name="back" />
        </Link>
      )}

      <Link className="xs-wordmark" to="/dashboard" aria-label={zh ? '星枢，返回主页' : 'XingShu, back to home'}>
        <XsMark />
        <span>{zh ? '星枢' : 'XingShu'}</span>
      </Link>

      <nav className="xs-nav" aria-label={zh ? '主导航' : 'Main'}>
        {NAV.map((item) => {
          const current = tab === item.key;
          return (
            <NavLink key={item.key} to={item.to} className={`xs-nav-item${current ? ' is-current' : ''}`} aria-current={current ? 'page' : undefined}>
              {current && <span className="xs-dot" aria-hidden="true" />}
              <span className="xs-hold" data-label={zh ? item.zh : item.en}>
                {zh ? item.zh : item.en}
              </span>
            </NavLink>
          );
        })}
      </nav>

      {/* 二级页面的名字跟在导航后面；返回键在窗口最左上角（见上面）。 */}
      {subPage && (
        <div className="xs-topbar-sub">
          <span className="xs-topbar-title">{zh ? subPage.titleZh : subPage.titleEn}</span>
        </div>
      )}

      <div className="xs-topbar-right" data-no-drag>
        <NavLink
          to="/settings"
          className={`xs-nav-item${tab === 'settings' ? ' is-current' : ''}`}
          aria-current={tab === 'settings' ? 'page' : undefined}
        >
          {tab === 'settings' && <span className="xs-dot" aria-hidden="true" />}
          <span className="xs-hold" data-label={zh ? '设置' : 'Settings'}>
            {zh ? '设置' : 'Settings'}
          </span>
        </NavLink>

        <div className="xs-pop-host" ref={menu.host}>
          {tab === 'account' && <span className="xs-dot xs-account-dot" aria-hidden="true" />}
          {recovering ? (
            <button
              type="button"
              className="xs-account"
              aria-label={recoverWords}
              // 英文窄窗口里只剩图标，提示里要先写出那句话。
              title={recoveryPending ? (zh ? '前往星枢账号页查看原因并重试' : `${recoverWords}. See why and try again on the account page`) : zh ? undefined : recoverWords}
              onClick={() => navigate('/platform-account')}
            >
              <span className="xs-avatar xs-account-mark" aria-hidden="true">
                {recoveryPending ? '!' : '…'}
              </span>
              <span className="xs-account-words">{recoverWords}</span>
            </button>
          ) : !user ? (
            <button type="button" className={`xs-account is-guest${tab === 'account' ? ' is-current' : ''}`} onClick={() => openPlatformAuthModal('login')}>
              <span className="xs-hold" data-label={zh ? '登录' : 'Sign in'}>
                {zh ? '登录' : 'Sign in'}
              </span>
            </button>
          ) : (
            <>
              <button
                type="button"
                className="xs-account"
                title={user.displayName}
                aria-label={zh ? `星枢账号：${user.displayName}` : `XingShu account: ${user.displayName}`}
                aria-haspopup="menu"
                aria-expanded={menu.open}
                onClick={() => menu.setOpen((open) => !open)}
              >
                <AccountAvatar name={user.displayName || user.username} avatarUrl={user.avatarUrl} />
                <span className="xs-account-name">{user.displayName}</span>
              </button>
              {menu.open && (
                <div className="xs-pop xs-account-pop" role="menu">
                  <div className="xs-account-head">
                    <strong>{user.displayName}</strong>
                    <span className="xs-muted xs-small">
                      {zh ? `已绑定 ${gameBindings.length} 个游戏账号` : counted(gameBindings.length, 'linked game account')}
                    </span>
                  </div>
                  <button type="button" role="menuitem" className="xs-menu-item" onClick={choose(() => navigate('/platform-account?tab=profile'))}>
                    {zh ? '我的星枢账号' : 'My XingShu account'}
                  </button>
                  <button type="button" role="menuitem" className="xs-menu-item" onClick={choose(() => navigate('/platform-account?tab=game-bindings'))}>
                    {zh ? '绑定游戏账号' : 'Link game accounts'}
                  </button>
                  <button type="button" role="menuitem" className="xs-menu-item" onClick={choose(openCreateProjectModal)}>
                    {zh ? '发布新模组' : 'Publish a mod I made'}
                  </button>
                  <button type="button" role="menuitem" className="xs-menu-item" onClick={choose(() => void logoutPlatformAccount())}>
                    {zh ? '退出登录' : 'Sign out'}
                  </button>
                </div>
              )}
            </>
          )}
        </div>

        <div className="xs-window-controls">
          <button type="button" aria-label={zh ? '最小化' : 'Minimize'} onClick={() => runWindowAction('minimize')}>
            <Minus size={15} aria-hidden="true" />
          </button>
          <button
            type="button"
            aria-label={maximized ? (zh ? '还原窗口' : 'Restore window') : zh ? '最大化' : 'Maximize'}
            onClick={() => runWindowAction('toggleMaximize')}
          >
            {maximized ? <Copy size={13} aria-hidden="true" /> : <Square size={12} aria-hidden="true" />}
          </button>
          <button type="button" className="is-close" aria-label={zh ? '关闭' : 'Close'} onClick={() => runWindowAction('close')}>
            <X size={16} aria-hidden="true" />
          </button>
        </div>
      </div>
    </header>
    {/* 对话框要盖住整个窗口，放在顶栏旁边，不放在里面。 */}
    <CodeConfirm />
    </>
  );
}
