import React, { useEffect, useId, useState } from 'react';
import { createPortal } from 'react-dom';
import { Link, useLocation } from 'react-router-dom';
import { LogIn, UserPlus, X } from 'lucide-react';
import { useTranslation } from '../../i18n';
import { useLauncherTheme } from '../../pages/launcher/launcherTheme';
import { isTauriRuntime } from '../../shared/runtime';
import {
  closePlatformAuthModal,
  loginPlatformAccount,
  openPlatformAuthModal,
  platformSessionGeneration,
  registerPlatformAccount,
  retryPlatformLoginPersistence,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import './platform-account.css';

type Account = ReturnType<typeof usePlatformAccount>;
type PersistenceIssue = NonNullable<Account['persistenceIssue']>;

export function RememberLoginChoice({ checked, disabled, onChange }: {
  checked: boolean; disabled: boolean; onChange: (value: boolean) => void;
}) {
  const zh = useTranslation().locale === 'zh-CN';
  const hint = useId();
  return (
    <div className="xp-remember">
      <label>
        <input type="checkbox" checked={checked} disabled={disabled} aria-describedby={hint}
          onChange={event => onChange(event.target.checked)} />
        {isTauriRuntime()
          ? (zh ? '在此启动器记住登录状态' : 'Keep me signed in to this launcher')
          : (zh ? '在此浏览器记住登录状态' : 'Keep me signed in on this browser')}
      </label>
      <small id={hint}>{zh
        ? '共享电脑请取消勾选。仅适用于当前星枢平台账号，游戏云端需单独扫码授权。'
        : 'Uncheck on shared computers. This applies only to the current XingShu account. Game cloud access requires a separate QR sign-in.'}</small>
    </div>
  );
}

export function loginStorageMessage(issue: PersistenceIssue, zh: boolean, signedIn = true) {
  if (issue === 'read') return zh
    ? '无法读取本机保存的平台登录状态，旧登录可能仍在。请检查存储权限后重新打开或登录。'
    : 'Saved sign-ins could not be read and may still exist. Check storage permissions, then reopen or sign in again.';
  if (issue === 'clear') return zh
    ? '无法确认已清除本机保存的平台登录状态。共享电脑上可能仍可登录，请检查存储权限后重试。'
    : 'A saved sign-in may still be available on this device. Check storage permissions and try removing it again.';
  if (!signedIn) return zh ? '未能保存平台登录状态，请检查存储权限并重试。'
    : 'Could not save your sign-in. Check storage permissions and try again.';
  return zh
    ? '未能保存平台登录状态。本次登录仍可使用，下次可能需要重新登录。'
    : 'Could not save your sign-in. You can continue this session, but you may need to sign in again next time.';
}

function StorageNotice({ issue, signedIn }: { issue: PersistenceIssue; signedIn: boolean }) {
  const zh = useTranslation().locale === 'zh-CN';
  const [dismissed, setDismissed] = useState(false);
  const [retry, setRetry] = useState<'ready' | 'pending' | 'failed'>('ready');
  const { pathname, search } = useLocation();
  const settings = isTauriRuntime() ? '/platform-account' : '/account';
  // The settings page includes the same warning next to the retry action.
  if (dismissed || (signedIn && (pathname === settings || pathname === '/platform-account')
      && new URLSearchParams(search).get('tab') === 'settings')) return null;
  return (
    <aside className="xp-storage-notice" role="alert">
      <div>
        {loginStorageMessage(issue, zh, signedIn)}
        {retry === 'failed' && <p>{zh ? '重试失败，请检查存储权限。' : 'Retry failed. Check storage permissions.'}</p>}
        <div className="xp-storage-actions">
          {issue !== 'read' && <button type="button" className="xp-btn-secondary" disabled={retry === 'pending'}
            onClick={async () => {
              setRetry('pending');
              try { await retryPlatformLoginPersistence(); setRetry('ready'); }
              catch { setRetry('failed'); }
            }}>{retry === 'pending' ? (zh ? '正在重试…' : 'Retrying…') : (zh ? '重试' : 'Retry')}</button>}
          {signedIn && <Link to={settings + '?tab=settings'}>{zh ? '打开账号设置' : 'Open account settings'}</Link>}
        </div>
      </div>
      <button type="button" className="xp-close-btn" aria-label={zh ? '关闭提示' : 'Dismiss'}
        onClick={() => setDismissed(true)}><X size={16} /></button>
    </aside>
  );
}

export const PlatformAuthModal: React.FC = () => {
  const { authModalMode, persistenceIssue, user } = usePlatformAccount();
  const { theme } = useLauncherTheme();
  const isDesktop = isTauriRuntime();
  if (!authModalMode && !persistenceIssue) return null;
  return createPortal(
    <div className={`xp-scope ${isDesktop ? 'is-desktop' : ''}`} data-pcl-theme={isDesktop ? theme : undefined}>
      {authModalMode ? <AuthForm mode={authModalMode} /> : persistenceIssue &&
        <StorageNotice key={platformSessionGeneration() + ':' + persistenceIssue} issue={persistenceIssue} signedIn={!!user} />}
    </div>,
    document.body,
  );
};

// Login and registration share a choice within one dialog. Closing it clears
// the credentials and starts the next account with a fresh form.
function AuthForm({ mode }: { mode: NonNullable<Account['authModalMode']> }) {
  const { locale } = useTranslation();
  const zh = locale === 'zh-CN';

  const [username, setUsername] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [rememberLogin, setRemember] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => { setError(''); }, [mode]);
  useEffect(() => {
    if (busy) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') closePlatformAuthModal();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [busy]);

  const isRegister = mode === 'register';

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (busy) return;
    setError('');
    setBusy(true);
    try {
      if (isRegister) {
        await registerPlatformAccount({
          username: username.trim(),
          displayName: displayName.trim() || username.trim(),
          email: email.trim(),
          password,
          rememberLogin,
        });
      } else {
        await loginPlatformAccount({
          username: username.trim(),
          password,
          rememberLogin,
        });
      }
      setPassword('');
      closePlatformAuthModal();
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBusy(false);
    }
  };

  return (
      <div className="xp-modal-backdrop" onClick={busy ? undefined : closePlatformAuthModal}>
        <div
          className="xp-modal xp-auth-modal"
          role="dialog"
          aria-modal="true"
          aria-busy={busy}
          aria-label={zh ? '星枢平台账号登录与注册' : 'XingShu Platform Account Sign In'}
          onClick={(e) => e.stopPropagation()}
        >
          <header className="xp-modal-head">
            <div>
              <h2>{zh ? '星枢平台账号' : 'XingShu Platform Account'}</h2>
              <p className="xp-modal-sub">
                {zh
                  ? '全端通用的星枢社区身份：用于发布 Mod、同步收藏与绑定游戏账号'
                  : 'Unified XingShu identity for publishing mods, syncing collections, and linking game UIDs'}
              </p>
            </div>
            <button
              type="button"
              className="xp-close-btn"
              disabled={busy}
              onClick={closePlatformAuthModal}
              aria-label={zh ? '关闭' : 'Close'}
            >
              <X size={16} />
            </button>
          </header>

          <div className="xp-seg-tabs" role="tablist">
            <button
              type="button"
              role="tab"
              disabled={busy}
              aria-selected={!isRegister}
              className={!isRegister ? 'is-active' : ''}
              onClick={() => openPlatformAuthModal('login')}
            >
              {zh ? '登录已有账号' : 'Sign In'}
            </button>
            <button
              type="button"
              role="tab"
              disabled={busy}
              aria-selected={isRegister}
              className={isRegister ? 'is-active' : ''}
              onClick={() => openPlatformAuthModal('register')}
            >
              {zh ? '注册新账号' : 'Create Account'}
            </button>
          </div>

          <form className="xp-form" onSubmit={(e) => void handleSubmit(e)}>
            {error && <div className="xp-alert-err" role="alert">{error}</div>}

            <div className="xp-field">
              <label htmlFor="xp-auth-username">
                {isRegister
                  ? zh
                    ? '用户名 *'
                    : 'Username *'
                  : zh
                  ? '用户名或邮箱 *'
                  : 'Username or Email *'}
              </label>
              <input
                id="xp-auth-username"
                type="text"
                required
                disabled={busy}
                autoFocus
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder={isRegister ? 'xingshu_creator' : zh ? '输入星枢用户名或邮箱…' : 'Enter username or email…'}
              />
              {isRegister && (
                <small>{zh ? '3~24 位字母、数字、下划线、点或连字符。' : '3–24 chars: letters, digits, _, ., -'}</small>
              )}
            </div>

            {isRegister && (
              <div className="xp-grid-2">
                <div className="xp-field">
                  <label htmlFor="xp-auth-display">{zh ? '显示昵称' : 'Display Name'}</label>
                  <input
                    id="xp-auth-display"
                    type="text"
                    disabled={busy}
                    maxLength={32}
                    value={displayName}
                    onChange={(e) => setDisplayName(e.target.value)}
                    placeholder={zh ? '例如：星枢旅人' : 'Display name'}
                  />
                </div>
                <div className="xp-field">
                  <label htmlFor="xp-auth-email">{zh ? '邮箱 (可选)' : 'Email (optional)'}</label>
                  <input
                    id="xp-auth-email"
                    type="email"
                    disabled={busy}
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder="name@example.com"
                  />
                </div>
              </div>
            )}

            <div className="xp-field">
              <label htmlFor="xp-auth-password">{zh ? '密码 *' : 'Password *'}</label>
              <input
                id="xp-auth-password"
                type="password"
                required
                disabled={busy}
                minLength={8}
                maxLength={128}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder={zh ? '至少 8 位密码…' : 'At least 8 characters…'}
              />
            </div>

            <RememberLoginChoice checked={rememberLogin} onChange={setRemember} disabled={busy} />

            <footer className="xp-modal-foot">
              <button type="button" className="xp-btn-secondary" disabled={busy} onClick={closePlatformAuthModal}>
                {zh ? '取消' : 'Cancel'}
              </button>
              <button type="submit" className="xp-btn-primary" disabled={busy}>
                {isRegister ? <UserPlus size={15} /> : <LogIn size={15} />}
                <span>
                  {busy
                    ? zh
                      ? '处理中…'
                      : 'Submitting…'
                    : isRegister
                    ? zh
                      ? '创建星枢账号'
                      : 'Create Account'
                    : zh
                    ? '立即登录'
                    : 'Sign In'}
                </span>
              </button>
            </footer>
          </form>
        </div>
      </div>
  );
}
