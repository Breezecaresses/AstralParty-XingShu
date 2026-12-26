import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { Link, useLocation } from 'react-router-dom';
import { isPlatformAdmin, openPlatformAuthModal, usePlatformAccount } from '../../shared/platformAccountClient';
import { Mark } from '../launcher/Glyph';
import { useScheme } from '../scheme';
import { TAB_GLYPHS } from './account/glyphs';
import { readTab, TABS } from './account/tabs';
import { Avatar } from './Avatar';
import { toEntry } from './focus';
import { Shape } from './shapes';
import { useZh } from './shell';
import { setSwitchTrouble, signOut, switchAccount, useSwitchTrouble, type SwitchTrouble } from './switchAccount';
import { useMedia } from './useMedia';

function SwitchNotice({ trouble, onClose }: { trouble: SwitchTrouble; onClose: () => void }) {
  const zh = useZh();
  const { scheme } = useScheme();
  return createPortal(
    <aside className="xs-portal xsw-notice" data-xs-scheme={scheme} role="alert">
      <p>
        {trouble === 'expired'
          ? zh ? '切换失败，请重新登录该账号。' : 'Could not switch. Sign in to that account again.'
          : zh ? '切换失败，网络恢复后可以重试登录。' : 'Could not switch. Try again when you are back online.'}
      </p>
      <div className="xsw-notice-acts">
        {trouble === 'expired' && (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => { onClose(); openPlatformAuthModal('login'); }}>{zh ? '登录' : 'Sign in'}</button>
        )}
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={onClose}>{zh ? '关闭' : 'Close'}</button>
      </div>
    </aside>,
    document.body,
  );
}

/** 顶栏右边的账号。 */
export function AccountMenu() {
  const { user } = usePlatformAccount();
  const trouble = useSwitchTrouble();
  // 登录上了，这句话就过时了。
  useEffect(() => {
    if (user) setSwitchTrouble(null);
  }, [user]);
  return (
    <>
      <Account />
      {trouble && !user && <SwitchNotice trouble={trouble} onClose={() => { setSwitchTrouble(null); toEntry(); }} />}
    </>
  );
}

/** 没登录是“登录”，登录后是头像和菜单，登录状态没读回来时说清楚在等什么。 */
function Account() {
  const zh = useZh();
  const tight = useMedia('(max-width: 900px)');
  const { user, savedAccounts, loaded, recoveryPending } = usePlatformAccount();
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const { pathname, search } = useLocation();

  /** 收起菜单。焦点在菜单里的先还给头像，不然菜单一没，焦点就掉回整页的开头。 */
  const close = () => {
    if (box.current?.querySelector('.xsw-account-menu')?.contains(document.activeElement)) button.current?.focus({ preventScroll: true });
    setOpen(false);
  };
  useEffect(close, [pathname, search, user?.id]);

  /** 自己切换了账号、退出了登录：头像那个按钮会换成别的，读回来以前还要换一次，焦点跟着走。 */
  const follow = useRef(false);
  useEffect(() => {
    if (!follow.current) return undefined;
    if (loaded) follow.current = false;
    const timer = toEntry();
    return () => window.clearTimeout(timer);
  }, [user?.id, loaded, recoveryPending]);

  useEffect(() => {
    if (!open) return;
    const outside = (event: Event) => {
      if (!box.current?.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      // 这一下只关菜单。首页也听 Esc（清空搜索），看到已经有人处理就不再动。
      event.preventDefault();
      setOpen(false);
      button.current?.focus();
    };
    document.addEventListener('pointerdown', outside);
    document.addEventListener('focusin', outside);
    document.addEventListener('keydown', onKey, true);
    return () => {
      document.removeEventListener('pointerdown', outside);
      document.removeEventListener('focusin', outside);
      document.removeEventListener('keydown', onKey, true);
    };
  }, [open]);

  if (!user) {
    if (recoveryPending) {
      return (
        <Link className="xs-btn xs-btn--quiet xsw-top-btn" to="/account" aria-label={!zh && tight ? 'Retry sign-in' : undefined} title={zh ? '暂时无法恢复登录，点此重试' : 'Could not restore the sign-in. Click to retry.'}>
          {zh ? '重试登录' : tight ? 'Retry' : 'Retry sign-in'}
        </Link>
      );
    }
    if (!loaded) return <Link className="xsw-avatar xsw-avatar--wait" to="/account" aria-label={zh ? '正在恢复登录' : 'Restoring the sign-in'} />;
    return (
      <button type="button" className="xs-btn xs-btn--quiet xsw-top-btn" onClick={() => openPlatformAuthModal('login')}>
        {zh ? '登录' : 'Sign in'}
      </button>
    );
  }

  const others = savedAccounts.filter((account) => account.user.id !== user.id);
  const at = pathname === '/account' || pathname === '/platform-account' ? readTab(new URLSearchParams(search)).tab : '';
  return (
    <div className="xsw-account" ref={box}>
      <button
        ref={button}
        type="button"
        className="xsw-account-btn"
        aria-expanded={open}
        aria-controls="xsw-account-menu"
        aria-label={zh ? `账号：${user.displayName || user.username}` : `Account: ${user.displayName || user.username}`}
        onClick={() => setOpen((value) => !value)}
      >
        <Avatar name={user.displayName || user.username} url={user.avatarUrl} size={36} />
      </button>
      {open && (
        <div className="xs-pop xsw-account-menu" id="xsw-account-menu">
          <div className="xsw-account-who">
            <Avatar name={user.displayName || user.username} url={user.avatarUrl} size={44} />
            <div>
              <strong>{user.displayName || user.username}</strong>
              <small>@{user.username}{user.uid ? ` #${user.uid}` : ''}</small>
            </div>
          </div>
          {/* 和账号页最上面那一行是同样的六格，直接到要去的那一格。 */}
          <nav className="xsw-account-cells" aria-label={zh ? '账号' : 'Account'}>
            {TABS.map((tab) => (
              <Link key={tab.id} to={tab.id === 'profile' ? '/account' : `/account?tab=${tab.id}`} aria-current={tab.id === at ? 'page' : undefined} onClick={close}>
                <Shape paths={TAB_GLYPHS[tab.id]} /><span>{zh ? tab.zh : tab.en}</span>
              </Link>
            ))}
          </nav>
          <Link className="xs-menu-item" to={`/author/${encodeURIComponent(String(user.uid > 0 ? user.uid : user.username))}`}>
            {zh ? '我的作者主页' : 'My author page'}
          </Link>
          {isPlatformAdmin(user) && <Link className="xs-menu-item" to="/admin">{zh ? '管理后台' : 'Admin'}</Link>}
          <hr />
          {others.map(({ user: other }) => (
            <button key={other.id} type="button" className="xs-menu-item" onClick={() => { close(); follow.current = true; void switchAccount(other.id); }}>
              <Avatar name={other.displayName || other.username} url={other.avatarUrl} size={24} />
              <span>{zh ? `切换到 ${other.displayName || other.username}` : `Switch to ${other.displayName || other.username}`}</span>
            </button>
          ))}
          <button type="button" className="xs-menu-item" onClick={() => { close(); openPlatformAuthModal('login'); }}>
            <Mark name="plus" />{zh ? '登录其他账号' : 'Use another account'}
          </button>
          <button type="button" className="xs-menu-item" onClick={() => { close(); follow.current = true; signOut(); }}>
            {zh ? '退出登录' : 'Sign out'}
          </button>
        </div>
      )}
    </div>
  );
}
